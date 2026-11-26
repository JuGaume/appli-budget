# Déploiement sur le portable Linux

Ce guide installe Budget Foyer sur un portable Linux (Debian/Ubuntu ; équivalents Fedora indiqués) pour
qu'il soit accessible depuis les téléphones et ordinateurs du foyer, sur le réseau local, en HTTP.

> **Attention : l'application ne parle qu'en HTTP, sans chiffrement.**
> Ne l'exposez jamais sur Internet (pas de redirection de port sur la box, pas de tunnel public).
> Elle est prévue pour le réseau local uniquement ; limitez aussi l'accès par le pare-feu (étape 7).

## 1. Prérequis

- Un portable x86_64 avec Debian/Ubuntu (ou Fedora), `sudo`, et une adresse IP fixe ou réservée sur la box.
- Le dépôt du projet cloné sur le portable (par exemple dans `~/appli-budget`).
- Le SDK .NET 10 pour publier (sur le portable ou sur un autre poste), et le runtime ASP.NET Core 10 pour exécuter.

### Installer .NET 10

Debian/Ubuntu (le paquet est fourni par les dépôts de la distribution ou, sinon, par le dépôt Microsoft) :

```bash
sudo apt update
sudo apt install -y aspnetcore-runtime-10.0   # exécution
sudo apt install -y dotnet-sdk-10.0           # publication (si l'on publie sur ce portable)
dotnet --list-runtimes                        # doit afficher Microsoft.AspNetCore.App 10.x
```

Fedora : `sudo dnf install aspnetcore-runtime-10.0 dotnet-sdk-10.0`.

## 2. Utilisateur dédié

```bash
sudo useradd --system --create-home --home-dir /var/lib/budget --shell /usr/sbin/nologin budget
```

Fedora : identique (`useradd` est le même).

## 3. Publier l'application

Depuis le dépôt :

```bash
bash deploy/publish.sh ~/budget-foyer-publish   # en tant qu'utilisateur normal, pas root

sudo mkdir -p /opt/budget-foyer
sudo rsync -a --chown=root:root --delete --exclude /data/ --chmod=D755,F644 ~/budget-foyer-publish/ /opt/budget-foyer/
```

(Ne lancez pas `dotnet publish` avec `sudo` dans votre copie du dépôt : cela créerait des fichiers
appartenant à root. L'option `--exclude /data/ --chmod=D755,F644` garantit que la base de `/opt/budget-foyer/data` n'est jamais supprimée.)

Créez ensuite les dossiers de données et de sauvegardes, appartenant à `budget` :

```bash
sudo mkdir -p /opt/budget-foyer/data /var/backups/budget-foyer
sudo chown -R budget:budget /opt/budget-foyer/data /var/backups/budget-foyer   # après le rsync ci-dessus
sudo chmod 700 /opt/budget-foyer/data /var/backups/budget-foyer
```

La base SQLite est créée (et les migrations appliquées) automatiquement au démarrage dans
`/opt/budget-foyer/data/budget.db`. Un chemin relatif est toujours résolu par rapport au dossier de l'application.

## 4. Fichier d'environnement

Créez `/etc/budget-foyer.env` :

```ini
BUDGET_BACKUP_PASSPHRASE=une-longue-phrase-secrete-d-au-moins-12-caracteres
Backup__Directory=/var/backups/budget-foyer
```

```bash
sudo chown root:root /etc/budget-foyer.env
sudo chmod 600 /etc/budget-foyer.env
```

**Conservez aussi cette phrase secrète dans un gestionnaire de mots de passe.** Sans elle, les sauvegardes
(chiffrées) sont illisibles : si le portable est perdu, la phrase est la seule clé pour relire les copies sur Google Drive.
Le fichier est lu par systemd (`EnvironmentFile`) : mettez la phrase telle quelle, sans guillemets superflus
(systemd les interprète), et sur une seule ligne.

Autres réglages possibles (mêmes noms avec `__`) : `Backup__IntervalHours` (24 par défaut),
`ASPNETCORE_URLS` pour changer l'adresse d'écoute. Elle est fixée à `http://0.0.0.0:5080` dans le service
(`Environment=ASPNETCORE_URLS=...` de `/etc/systemd/system/budget-foyer.service`) ; pour la changer, ajoutez
`ASPNETCORE_URLS=http://0.0.0.0:8080` à `/etc/budget-foyer.env` (le fichier d'environnement l'emporte sur le service) ou modifiez
la ligne du service, puis `sudo systemctl daemon-reload && sudo systemctl restart budget-foyer`. Pensez à adapter le pare-feu (section 7).
Une sauvegarde est faite une minute après chaque démarrage puis toutes les 24 h ; les 30 plus récentes sont conservées.

## 5. Activer le service

```bash
sudo cp deploy/budget-foyer.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now budget-foyer
systemctl status budget-foyer
journalctl -u budget-foyer -f        # journaux
curl http://localhost:5080/health    # doit répondre : ok
```

## 6. Première visite

Depuis un navigateur du réseau : `http://<adresse-du-portable>:5080`. Tant que les deux comptes n'existent pas,
vous êtes redirigés vers `/Setup`, qui crée les 2 comptes (un par membre du foyer, mot de passe de 10 caractères minimum).
**Créez les deux comptes immédiatement après le premier démarrage** : tant que le second compte n'existe pas,
`/Setup` reste ouverte à tout le réseau local. Une fois les deux comptes créés, la page `/Setup` n'est plus utilisable.

## 7. Pare-feu limité au réseau local

Ubuntu/Debian (`ufw`) — adaptez le sous-réseau à votre box :

```bash
sudo ufw allow from 192.168.1.0/24 to any port 5080 proto tcp
sudo ufw allow OpenSSH      # si vous administrez à distance, AVANT d'activer
sudo ufw enable
sudo ufw status
```

Fedora (`firewalld`) :

```bash
sudo firewall-cmd --permanent --add-rich-rule='rule family="ipv4" source address="192.168.1.0/24" port port="5080" protocol="tcp" accept'
sudo firewall-cmd --reload
```

Ne créez aucune règle de redirection de port (NAT) sur la box vers ce portable.

## 8. Synchroniser les sauvegardes avec Google Drive (rclone)

Les sauvegardes `budget-AAAAMMJJ-HHMMSS.bak` sont déjà chiffrées : elles peuvent être copiées telles quelles.

```bash
sudo apt install -y rclone           # Fedora : sudo dnf install rclone
sudo -u budget rclone config         # créer un remote « gdrive » (type drive) ; suivre l'autorisation navigateur
sudo -u budget rclone mkdir gdrive:budget-foyer
sudo -u budget rclone copy /var/backups/budget-foyer gdrive:budget-foyer --include "budget-*.bak"
```

L'utilisateur `budget` a pour répertoire personnel `/var/lib/budget`, où rclone range sa configuration
(`~/.config/rclone/rclone.conf`). Le service systemd ci-dessous doit donc s'exécuter sous `budget`.

On utilise volontairement `rclone copy` et non `rclone sync` : une suppression locale (rotation des 30 plus
récentes, erreur de manipulation) ne supprime jamais les copies sur Drive. Conséquence : Drive accumule les
sauvegardes ; supprimez de temps en temps les plus anciennes à la main (ou
`rclone delete gdrive:budget-foyer --min-age 180d`).

### Planification avec un timer systemd

`/etc/systemd/system/budget-foyer-rclone.service` :

```ini
[Unit]
Description=Copie des sauvegardes Budget Foyer vers Google Drive
After=network-online.target
Wants=network-online.target

[Service]
Type=oneshot
User=budget
Group=budget
ExecStart=/usr/bin/rclone copy /var/backups/budget-foyer gdrive:budget-foyer --include "budget-*.bak"
```

`/etc/systemd/system/budget-foyer-rclone.timer` :

```ini
[Unit]
Description=Copie quotidienne des sauvegardes Budget Foyer

[Timer]
OnCalendar=*-*-* 03:30:00
Persistent=true

[Install]
WantedBy=timers.target
```

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now budget-foyer-rclone.timer
sudo systemctl start budget-foyer-rclone.service && journalctl -u budget-foyer-rclone -n 20
```

Alternative cron (`sudo -u budget crontab -e`) :
`30 3 * * * rclone copy /var/backups/budget-foyer gdrive:budget-foyer --include "budget-*.bak"`

## 9. Restaurer une sauvegarde

Si besoin, récupérez d'abord le fichier depuis Drive (`rclone copy gdrive:budget-foyer/budget-….bak /var/backups/budget-foyer/`).
**Arrêtez le service avant de restaurer** : la restauration remplace le fichier de base et ne doit pas
se faire pendant que l'application l'utilise.

```bash
sudo systemctl stop budget-foyer

# 1. Copie de sécurité de la base actuelle (avant toute restauration)
sudo cp /opt/budget-foyer/data/budget.db ~/budget-avant-restauration.db

# 2. Restauration : systemd lit lui-même /etc/budget-foyer.env (lisible par root seulement)
sudo systemd-run --pipe --wait -p User=budget -p Group=budget \
  -p EnvironmentFile=/etc/budget-foyer.env -p WorkingDirectory=/opt/budget-foyer \
  /usr/bin/dotnet /opt/budget-foyer/BudgetFoyer.Web.dll restore /var/backups/budget-foyer/budget-AAAAMMJJ-HHMMSS.bak

sudo systemctl start budget-foyer
```

La commande affiche `Restauration terminée : …` (code de sortie 0) ou `Échec de la restauration : …`
(code 1, base inchangée : mauvaise phrase secrète, fichier altéré ou tronqué). Elle ne démarre pas le serveur web.
Les clés de session (`data/keys`) ne font pas partie des sauvegardes : après une restauration, il suffit de se reconnecter.

## 10. Mettre à jour l'application

```bash
cd ~/appli-budget && git pull
bash deploy/publish.sh ~/budget-foyer-publish     # en tant qu'utilisateur normal
sudo systemctl stop budget-foyer
sudo rsync -a --chown=root:root --delete --exclude /data/ --chmod=D755,F644 ~/budget-foyer-publish/ /opt/budget-foyer/
sudo systemctl start budget-foyer
```

Les migrations de base de données s'appliquent automatiquement au démarrage. Le dossier `data/` (base et clés de session) et les
sauvegardes ne sont pas touchés : les utilisateurs restent connectés après une mise à jour. Pensez à vérifier `journalctl -u budget-foyer -n 50` et
`curl http://localhost:5080/health` après la mise à jour.
