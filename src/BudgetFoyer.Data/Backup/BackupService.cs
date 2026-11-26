// Encrypted backup file format ("BFB1"), all integers little-endian:
//
//   offset  size  field
//   0       4     ASCII magic "BFB1"
//   4       4     int32 PBKDF2-SHA256 iteration count
//   8       16    random salt
//   24      12    random AES-GCM nonce
//   36      16    AES-GCM authentication tag
//   52      n     ciphertext (a consistent copy of the SQLite file made with VACUUM INTO)
//
// Key = PBKDF2-SHA256(passphrase as UTF-8, salt, iterations) -> 32 bytes (AES-256).
// The first 24 bytes (magic + iterations + salt) are authenticated as GCM associated data.
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace BudgetFoyer.Data;

public sealed class BackupService
{
    public const int MinIterations = 600_000;
    public const int MaxIterations = 10_000_000;
    public const int KeptBackups = 30;

    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int HeaderSize = 4 + 4 + SaltSize; // authenticated part
    private const int FixedSize = HeaderSize + NonceSize + TagSize;
    private static readonly byte[] Magic = "BFB1"u8.ToArray();

    private readonly string _dbPath;
    private readonly string _backupDir;
    private readonly byte[] _passphrase;
    private readonly int _iterations;
    private readonly TimeProvider _time;

    public BackupService(string dbPath, string backupDir, string passphrase,
        int iterations = MinIterations, TimeProvider? timeProvider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dbPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(backupDir);
        ArgumentException.ThrowIfNullOrEmpty(passphrase);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, MinIterations);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, MaxIterations);
        _dbPath = dbPath;
        _backupDir = backupDir;
        _passphrase = Encoding.UTF8.GetBytes(passphrase);
        _iterations = iterations;
        _time = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Creates an encrypted backup and returns its full path.</summary>
    public async Task<string> CreateAsync()
    {
        Directory.CreateDirectory(_backupDir);

        // Plaintext copy lives in the system temp folder, never in the backup folder.
        var plainCopy = Path.Combine(Path.GetTempPath(), $"budget-vacuum-{Guid.NewGuid():N}.tmp");
        var partial = Path.Combine(_backupDir, $"budget-{Guid.NewGuid():N}.bak.tmp");
        try
        {
            VacuumInto(plainCopy);
            var plain = await File.ReadAllBytesAsync(plainCopy);
            var encrypted = Encrypt(plain);
            await File.WriteAllBytesAsync(partial, encrypted);
            var final = MoveToUniqueName(partial);
            Rotate();
            return final;
        }
        finally
        {
            DeleteQuietly(plainCopy);
            DeleteQuietly(partial);
        }
    }

    /// <summary>Decrypts <paramref name="backupFile"/> fully in memory, then atomically replaces the target.</summary>
    public async Task RestoreAsync(string backupFile, string targetDbPath)
    {
        var data = await File.ReadAllBytesAsync(backupFile);
        var plain = Decrypt(data); // throws before anything is written

        var tmp = targetDbPath + ".restore-tmp";
        try
        {
            await File.WriteAllBytesAsync(tmp, plain);
            SqliteConnection.ClearAllPools();
            // Stale journal files from the replaced database must not be applied to the restored one.
            DeleteQuietly(targetDbPath + "-wal");
            DeleteQuietly(targetDbPath + "-shm");
            File.Move(tmp, targetDbPath, overwrite: true);
        }
        finally
        {
            DeleteQuietly(tmp);
        }
    }

    private void VacuumInto(string destination)
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString();
        using var connection = new SqliteConnection(cs);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"VACUUM INTO '{destination.Replace("'", "''")}'";
        command.ExecuteNonQuery();
    }

    private byte[] Encrypt(byte[] plain)
    {
        var output = new byte[FixedSize + plain.Length];
        Magic.CopyTo(output, 0);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(4, 4), _iterations);
        var salt = output.AsSpan(8, SaltSize);
        var nonce = output.AsSpan(HeaderSize, NonceSize);
        var tag = output.AsSpan(HeaderSize + NonceSize, TagSize);
        RandomNumberGenerator.Fill(salt);
        RandomNumberGenerator.Fill(nonce);

        var key = Rfc2898DeriveBytes.Pbkdf2(_passphrase, salt, _iterations, HashAlgorithmName.SHA256, 32);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plain, output.AsSpan(FixedSize), tag, output.AsSpan(0, HeaderSize));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
        return output;
    }

    private byte[] Decrypt(byte[] data)
    {
        if (data.Length < FixedSize)
            throw new InvalidDataException("Fichier de sauvegarde tronqué ou invalide.");
        if (!data.AsSpan(0, 4).SequenceEqual(Magic))
            throw new InvalidDataException("Format de sauvegarde inconnu.");
        var iterations = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4, 4));
        if (iterations < MinIterations || iterations > MaxIterations)
            throw new CryptographicException("Paramètres de dérivation de clé refusés.");

        var salt = data.AsSpan(8, SaltSize);
        var nonce = data.AsSpan(HeaderSize, NonceSize);
        var tag = data.AsSpan(HeaderSize + NonceSize, TagSize);
        var cipher = data.AsSpan(FixedSize);
        var plain = new byte[cipher.Length];

        var key = Rfc2898DeriveBytes.Pbkdf2(_passphrase, salt, iterations, HashAlgorithmName.SHA256, 32);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, cipher, tag, plain, data.AsSpan(0, HeaderSize));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
        return plain;
    }

    /// <summary>Moves the finished temp file to <c>budget-yyyyMMdd-HHmmss.bak</c> (counter suffix on collision).</summary>
    private string MoveToUniqueName(string partial)
    {
        var stamp = _time.GetUtcNow().ToString("yyyyMMdd-HHmmss");
        for (var attempt = 0; ; attempt++)
        {
            var name = attempt == 0 ? $"budget-{stamp}.bak" : $"budget-{stamp}-{attempt}.bak";
            var path = Path.Combine(_backupDir, name);
            try
            {
                File.Move(partial, path, overwrite: false);
                return path;
            }
            catch (IOException) when (File.Exists(path))
            {
                // taken by another backup in the same second; try the next suffix
            }
        }
    }

    private void Rotate()
    {
        var files = Directory.GetFiles(_backupDir, "budget-*.bak")
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
            .Skip(KeptBackups);
        foreach (var old in files) DeleteQuietly(old);
    }

    private static void DeleteQuietly(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
