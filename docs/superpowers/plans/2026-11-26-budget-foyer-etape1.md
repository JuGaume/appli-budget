# Budget foyer — étape 1 : plan d'implémentation

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Application web locale de budget mensuel pour un couple (budget habituel + exceptionnel, équilibrage 50/50, prévisionnel 12 mois, sauvegardes chiffrées).

**Architecture:** `Core` (domaine + calculs purs, sans EF), `Data` (EF Core SQLite), `Web` (Razor Pages + Identity + API minimale de santé). Les calculs sont des fonctions pures testées isolément ; les pages ne font que saisir et afficher.

**Tech Stack:** .NET 10 (SDK 10.0.x), ASP.NET Core Razor Pages, EF Core 10 SQLite, ASP.NET Core Identity, xUnit.

**Spec:** `docs/superpowers/specs/2026-11-26-budget-foyer-design.md`

## Global Constraints

- Cible `net10.0` ; solution au format `.slnx` ; `Nullable` et `ImplicitUsings` activés ; `TreatWarningsAsErrors` true.
- Montants : `decimal`, arrondi `Math.Round(x, 2, MidpointRounding.AwayFromZero)`.
- Identifiants de code en anglais, texte d'interface en français.
- Mois représenté par `readonly record struct YearMonth(int Year, int Month)` (aucun `DateTime` pour un mois).
- SQLite seul ; chaîne de connexion `Data Source=data/budget.db` (clé `ConnectionStrings:Budget`).
- Aucune donnée ni appel vers un service en ligne ; la sauvegarde écrit seulement dans un dossier local.
- Chaque tâche : tests d'abord, `dotnet test` vert, un commit.

## Review Focus

- Mois sans aucune donnée : totaux à 0, aucun plantage.
- Dépense récurrente avec début après la fin, ou fin nulle (sans limite) : fin nulle = toujours active, début > fin = jamais active.
- Périodicité 12 mois (assurance annuelle) : lissée en montant/12 par mois actif.
- Contributions égales ou absentes : virement d'équilibrage 0, pas de montant négatif ni de direction.
- Passage d'année (décembre → janvier) dans le prévisionnel et `YearMonth.AddMonths`.
- Sauvegarde : mauvaise phrase secrète au déchiffrement échoue proprement (pas de fichier corrompu restauré).

---

### Task 1: Squelette de solution

**Files:**
- Create: `BudgetFoyer.slnx`, `Directory.Build.props`, `.gitignore`, `README.md`
- Create: `src/BudgetFoyer.Core/BudgetFoyer.Core.csproj`, `src/BudgetFoyer.Data/BudgetFoyer.Data.csproj`, `src/BudgetFoyer.Web/BudgetFoyer.Web.csproj` (+ `Program.cs`)
- Create: `tests/BudgetFoyer.Tests/BudgetFoyer.Tests.csproj`, `tests/BudgetFoyer.Tests/HealthTests.cs`

**Interfaces:**
- Produces: références Web→Data→Core, Tests→Core, Data, Web ; `public partial class Program` dans Web pour `WebApplicationFactory<Program>` ; endpoint `GET /health` renvoyant 200 `ok`.

- [ ] **Step 1:** Créer la solution et les projets via `dotnet new` ; paquets : `Microsoft.EntityFrameworkCore.Sqlite` (Data), `Microsoft.AspNetCore.Identity.EntityFrameworkCore` (Data), `Microsoft.AspNetCore.Mvc.Testing` + xUnit (Tests). Ignorer `bin/ obj/ data/ *.db backups/` dans `.gitignore`.
- [ ] **Step 2:** Test `HealthTests.Health_returns_ok` : `WebApplicationFactory<Program>`, `GET /health` → 200 et corps `ok`. Lancer `dotnet test` : échec attendu (404).
- [ ] **Step 3:** Ajouter `app.MapGet("/health", () => "ok");` et `public partial class Program;`.
- [ ] **Step 4:** `dotnet test` → PASS.
- [ ] **Step 5:** Commit `chore: scaffold solution`.

### Task 2: YearMonth et modèle de domaine

**Files:**
- Create: `src/BudgetFoyer.Core/YearMonth.cs`, `src/BudgetFoyer.Core/Model.cs`
- Test: `tests/BudgetFoyer.Tests/YearMonthTests.cs`

**Interfaces:**
- Produces (namespace `BudgetFoyer.Core`):
  - `readonly record struct YearMonth(int Year, int Month) : IComparable<YearMonth>` avec `AddMonths(int n)`, `ToString()` → `"2026-03"`, `static YearMonth Parse(string)`.
  - `enum Member { A = 0, B = 1 }`
  - `class Category { int Id; string Name }`
  - `class RecurringExpense { int Id; string Label; int CategoryId; decimal Amount; int PeriodMonths = 1; YearMonth Start; YearMonth? End; decimal MonthlyEquivalent => Round(Amount / PeriodMonths); bool IsActiveIn(YearMonth m) }`
  - `class Income { int Id; Member Member; string Label; decimal MonthlyAmount; YearMonth Start; YearMonth? End; bool IsActiveIn(YearMonth m) }`
  - `class Contribution { int Id; Member Member; YearMonth Month; decimal Planned; decimal? Actual; decimal Effective => Actual ?? Planned }`
  - `class ExceptionalExpense { int Id; YearMonth Month; string Label; int CategoryId; decimal Amount }`
  - `class CategoryActual { int Id; YearMonth Month; int CategoryId; decimal Amount }`

- [ ] **Step 1:** Tests : `AddMonths(1)` sur 2026-12 → 2027-01 ; `AddMonths(-1)` sur 2026-01 → 2025-12 ; `Parse("2026-03")` ; tri de comparaison ; `RecurringExpense` avec `PeriodMonths=12` et `Amount=1200` → `MonthlyEquivalent == 100`, `IsActiveIn` : `End == null` toujours actif après `Start`, `Start > End` jamais actif.
- [ ] **Step 2:** `dotnet test` → FAIL.
- [ ] **Step 3:** Implémenter les types ci-dessus (`YearMonth` valide `Month` 1–12, sinon `ArgumentOutOfRangeException`).
- [ ] **Step 4:** `dotnet test` → PASS.
- [ ] **Step 5:** Commit `feat(core): domain model and YearMonth`.

### Task 3: Calcul du budget d'un mois

**Files:**
- Create: `src/BudgetFoyer.Core/BudgetCalculator.cs`
- Test: `tests/BudgetFoyer.Tests/BudgetCalculatorTests.cs`

**Interfaces:**
- Consumes: types de la Task 2.
- Produces: `record BudgetData(IReadOnlyList<RecurringExpense> Recurring, IReadOnlyList<Income> Incomes, IReadOnlyList<ExceptionalExpense> Exceptional, IReadOnlyList<CategoryActual> Actuals, IReadOnlyList<Contribution> Contributions)` ; `record CategoryLine(int CategoryId, decimal Planned, decimal Exceptional, decimal? Actual, decimal Total)` ; `record MonthBudget(YearMonth Month, IReadOnlyList<CategoryLine> Lines, decimal TotalExpenses, decimal TotalIncome)` ; `static class BudgetCalculator { static MonthBudget ForMonth(BudgetData data, YearMonth month) }`.
- Règle : `Total = Actual ?? (Planned + Exceptional)` ; `TotalExpenses = Σ Total` ; `TotalIncome = Σ revenus actifs`.

- [ ] **Step 1:** Tests : (a) prévu 300 + exceptionnel 50 → ligne 350 ; (b) avec `Actual` 280 → ligne 280 ; (c) mois vide → totaux 0, `Lines` vide ; (d) récurrente annuelle 1200 → 100 ; (e) revenu terminé avant le mois ignoré.
- [ ] **Step 2:** FAIL. **Step 3:** Implémenter. **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(core): month budget calculation`.

### Task 4: Équilibrage 50/50

**Files:**
- Create: `src/BudgetFoyer.Core/SettlementCalculator.cs`
- Test: `tests/BudgetFoyer.Tests/SettlementTests.cs`

**Interfaces:**
- Produces: `record Settlement(Member? From, Member? To, decimal Amount)` ; `static Settlement SettlementCalculator.ForMonth(IReadOnlyList<Contribution> contributions, YearMonth month)`.
- Règle : `d = Σ Effective(A) − Σ Effective(B)` ; `Amount = Round(|d| / 2)` ; `From` = celui qui a le moins versé ; si `Amount == 0`, `From = To = null`.

- [ ] **Step 1:** Tests : A 2000 / B 1000 → B→A 500 ; égaux → montant 0 et `From == null` ; aucune contribution → 0 ; `Actual` prioritaire sur `Planned` ; contributions d'autres mois ignorées.
- [ ] **Step 2:** FAIL. **Step 3:** Implémenter. **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(core): 50/50 settlement`.

### Task 5: Prévisionnel sur 12 mois

**Files:**
- Create: `src/BudgetFoyer.Core/ForecastCalculator.cs`
- Test: `tests/BudgetFoyer.Tests/ForecastTests.cs`

**Interfaces:**
- Consumes: `BudgetCalculator.ForMonth`.
- Produces: `record ForecastRow(YearMonth Month, decimal Income, decimal Expenses, decimal Net, decimal Cumulative)` ; `static IReadOnlyList<ForecastRow> ForecastCalculator.Next12(BudgetData data, YearMonth from)` — 12 lignes consécutives à partir de `from`, `Net = Income − Expenses`, `Cumulative` = somme glissante.

- [ ] **Step 1:** Tests : 12 lignes ; départ 2026-11 finit en 2027-10 (passage d'année) ; une dépense qui se termine au milieu change le net à partir du mois suivant ; cumul correct ; données vides → 12 lignes à 0.
- [ ] **Step 2:** FAIL. **Step 3:** Implémenter. **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(core): 12-month forecast`.

### Task 6: Persistance EF Core SQLite

**Files:**
- Create: `src/BudgetFoyer.Data/BudgetDbContext.cs`, `src/BudgetFoyer.Data/BudgetRepository.cs`, migration initiale
- Test: `tests/BudgetFoyer.Tests/BudgetRepositoryTests.cs`

**Interfaces:**
- Produces: `BudgetDbContext : IdentityDbContext` avec `DbSet<>` pour chaque classe de la Task 2 (`YearMonth` stocké en `string` "yyyy-MM" via `ValueConverter`, `Member` en entier) ; `BudgetRepository(BudgetDbContext db)` avec `Task<BudgetData> LoadAsync()`, méthodes `Add/Update/Delete` pour chaque entité, `Task SeedCategoriesAsync()` créant : Prêt immobilier, Nounou, Courses, Énergie, Assurances, Loisirs, Autre (idempotent).

- [ ] **Step 1:** Tests sur SQLite en mémoire (`DataSource=:memory:` connexion ouverte) : aller-retour d'une `RecurringExpense` avec `End == null` ; `YearMonth` conservé ; `SeedCategoriesAsync` appelé deux fois → 7 catégories ; `LoadAsync` sur base vide → listes vides.
- [ ] **Step 2:** FAIL. **Step 3:** Implémenter + `dotnet ef migrations add Initial` (outil local via `dotnet-tools.json`). **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(data): EF Core SQLite persistence`.

### Task 7: Authentification à deux comptes

**Files:**
- Modify: `src/BudgetFoyer.Web/Program.cs`
- Create: `src/BudgetFoyer.Web/Pages/Setup.cshtml(.cs)`, `Pages/Login.cshtml(.cs)`, `Pages/Logout.cshtml(.cs)`
- Test: `tests/BudgetFoyer.Tests/AuthTests.cs`

**Interfaces:**
- Produces : Identity avec cookie ; toutes les pages sauf `/health`, `/Setup`, `/Login` exigent l'authentification (`AuthorizeFolder("/")` avec exceptions). `/Setup` crée les 2 comptes (nom affiché, mot de passe ≥ 10 caractères) et n'est plus accessible une fois 2 comptes existants (redirige vers `/Login`). Revendication `member` = `A` ou `B` selon l'ordre de création.

- [ ] **Step 1:** Tests : `/` anonyme → redirection vers `/Login` (ou `/Setup` s'il n'y a aucun compte) ; création du 1er puis 2e compte ; `/Setup` avec 2 comptes → redirection ; mot de passe trop court refusé ; mauvais mot de passe refusé sans détail sur l'existence du compte.
- [ ] **Step 2:** FAIL. **Step 3:** Implémenter. **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(web): two-account authentication`.

### Task 8: Pages revenus, contributions et dépenses habituelles

**Files:**
- Create: `src/BudgetFoyer.Web/Pages/Recurring/{Index,Edit}.cshtml(.cs)`, `Pages/Incomes/{Index,Edit}.cshtml(.cs)`, `Pages/Contributions/Index.cshtml(.cs)`
- Test: `tests/BudgetFoyer.Tests/RecurringPagesTests.cs`

**Interfaces:**
- Consumes: `BudgetRepository`. Produces : liste + création/modification/suppression d'une `RecurringExpense` (libellé, catégorie, montant, période 1/3/12 mois, début, fin facultative) ; idem `Income` ; la page Contributions édite `Planned` et `Actual` de chaque membre pour un mois donné (`?month=2026-11`).
- Validation : montant > 0 ; fin ≥ début si renseignée ; libellé non vide.

- [ ] **Step 1:** Tests via `WebApplicationFactory` authentifié : créer une récurrente valide → présente dans la liste ; montant 0 ou fin < début → erreur affichée, rien enregistré ; supprimer ; contribution `Actual` vide → retombe sur `Planned`.
- [ ] **Step 2:** FAIL. **Step 3:** Implémenter les pages. **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(web): recurring expenses, incomes, contributions`.

### Task 9: Dépenses exceptionnelles et totaux réels

**Files:**
- Create: `src/BudgetFoyer.Web/Pages/Exceptional/{Index,Edit}.cshtml(.cs)`, `Pages/Actuals/Index.cshtml(.cs)`
- Test: `tests/BudgetFoyer.Tests/ExceptionalPagesTests.cs`

**Interfaces:**
- Produces : saisie d'une `ExceptionalExpense` (mois, libellé, catégorie, montant > 0) ; page Actuals : une ligne par catégorie pour un mois, champ `Amount` facultatif (vide = supprime le réel) ; formulaire rapide en une ligne en haut de la liste Exceptional.

- [ ] **Step 1:** Tests : ajout d'une exceptionnelle apparaît dans le mois choisi seulement ; saisie d'un réel puis champ vidé supprime la ligne ; montant négatif refusé.
- [ ] **Step 2:** FAIL. **Step 3:** Implémenter. **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(web): exceptional expenses and actual totals`.

### Task 10: Tableau de bord mensuel et prévisionnel

**Files:**
- Create: `src/BudgetFoyer.Web/Pages/Index.cshtml(.cs)`, `Pages/Forecast.cshtml(.cs)`
- Modify: `Pages/Shared/_Layout.cshtml` (menu, mise en page adaptée au téléphone)
- Test: `tests/BudgetFoyer.Tests/DashboardTests.cs`

**Interfaces:**
- Consumes: `BudgetCalculator.ForMonth`, `SettlementCalculator.ForMonth`, `ForecastCalculator.Next12`.
- Produces : `/` affiche, pour `?month=` (défaut : mois courant), le tableau par catégorie (prévu / exceptionnel / réel / total), revenus, dépenses, solde, et la phrase d'équilibrage « *X doit Y,YY € à Z* » ou « Comptes équilibrés » ; navigation mois précédent/suivant ; `/Forecast` affiche le tableau des 12 mois.

- [ ] **Step 1:** Tests : base vide → page 200 avec « Comptes équilibrés » et totaux 0,00 € ; données connues → texte « B doit 500,00 € à A » (noms affichés) ; `month=2026-13` invalide → retombe sur le mois courant ; `/Forecast` contient 12 lignes.
- [ ] **Step 2:** FAIL. **Step 3:** Implémenter ; format monétaire `fr-FR`. **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(web): dashboard and forecast pages`.

### Task 11: Sauvegarde chiffrée

**Files:**
- Create: `src/BudgetFoyer.Data/Backup/BackupService.cs`, `src/BudgetFoyer.Web/BackupHostedService.cs`
- Test: `tests/BudgetFoyer.Tests/BackupTests.cs`

**Interfaces:**
- Produces : `BackupService(string dbPath, string backupDir, string passphrase)` avec `Task<string> CreateAsync()` (copie cohérente de la base via `VACUUM INTO`, chiffrée en AES-256-GCM, clé dérivée par PBKDF2-SHA256 ≥ 600 000 itérations et sel aléatoire, fichier `budget-yyyyMMdd-HHmmss.bak`) et `Task RestoreAsync(string backupFile, string targetDbPath)` ; mauvaise phrase → `CryptographicException`, fichier cible non modifié. Rotation : garde les 30 dernières. `BackupHostedService` lance une sauvegarde par jour ; configuration `Backup:Directory` (dossier synchronisé avec Google Drive) et `Backup:Passphrase` (variable d'environnement `BUDGET_BACKUP_PASSPHRASE`, jamais dans le dépôt).

- [ ] **Step 1:** Tests : création puis restauration → mêmes lignes ; mauvaise phrase → exception et cible intacte ; fichier chiffré ne contient pas le texte d'une valeur connue ; 35 sauvegardes → 30 restent ; fichier tronqué → exception.
- [ ] **Step 2:** FAIL. **Step 3:** Implémenter. **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat: encrypted backups`.

### Task 12: Déploiement sur le portable Linux

**Files:**
- Create: `deploy/budget-foyer.service`, `deploy/publish.sh`, `docs/deploiement.md`
- Modify: `src/BudgetFoyer.Web/appsettings.json`, `README.md`

**Interfaces:**
- Produces : écoute `http://0.0.0.0:5080` (clé `Urls`), migrations appliquées au démarrage, `publish.sh` (`dotnet publish -c Release -r linux-x64 --self-contained false -o /opt/budget-foyer`), unité systemd (utilisateur dédié, `EnvironmentFile=/etc/budget-foyer.env` pour la phrase secrète, `Restart=on-failure`), guide : installation du runtime .NET 10, pare-feu limité au réseau local, synchronisation du dossier de sauvegarde avec Google Drive (`rclone`), restauration.

- [ ] **Step 1:** Test : au démarrage sur un fichier de base absent, les migrations créent la base et `/health` répond (WebApplicationFactory avec chemin temporaire).
- [ ] **Step 2:** FAIL. **Step 3:** Implémenter le `Migrate()` au démarrage + fichiers de déploiement. **Step 4:** `dotnet test` complet → PASS ; `bash -n deploy/publish.sh`.
- [ ] **Step 5:** Commit `chore: linux deployment`.
