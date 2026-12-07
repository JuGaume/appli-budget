# Budget Foyer

Application web de budget pour un couple, en français.
Suivi des comptes, des dépenses et des revenus du foyer.
Construite avec .NET 10, Razor Pages, EF Core avec SQLite, htmx, Bootstrap et xUnit (bibliothèques servies en local, sans CDN).
Usage local uniquement : pas de compte ni de mot de passe, deux profils (les prénoms du foyer).
Structure : Core (domaine), Data (persistance), Web (interface), Tests.

## Fonctionnement

- Local uniquement : l'application n'écoute que sur la machine elle-même (`http://127.0.0.1:5080`, fixé par `ASPNETCORE_URLS` dans le service systemd et par `launchSettings.json` en développement). Ouvrez `http://localhost:5080` sur cette même machine.
- Pas de compte ni de mot de passe : à la première visite, l'application demande les deux prénoms du foyer (page `/Setup`) ; ils se modifient ensuite dans « Profils ».
- Base SQLite créée et migrée automatiquement au démarrage.
- Trois comptes : commun, et un compte personnel par membre, avec soldes de fin de mois et règlement des dépenses du foyer payées depuis un compte personnel.
- Dépenses habituelles : import en masse depuis un modèle Excel (page « Importer depuis Excel », avec aperçu avant validation).
- Sauvegardes chiffrées (AES-256-GCM) dans un dossier local, synchronisable avec Google Drive via rclone.

## Déploiement

Voir le guide complet : [docs/deploiement.md](docs/deploiement.md) (installation sur un portable Linux,
service systemd, sauvegardes, restauration, mise à jour).

## Développement

```bash
dotnet run --project src/BudgetFoyer.Web   # http://localhost:5080
dotnet test                                # lance tous les tests
```

## Sous Windows

Smart App Control peut bloquer la DLL compilée localement (erreur `0x800711C7`). Le plus simple est alors
d'utiliser WSL :

```powershell
wsl --install -d Ubuntu
```

Puis, dans le terminal Ubuntu :

```bash
sudo apt install -y dotnet-sdk-10.0 git
git clone <adresse-du-dépôt> appli-budget && cd appli-budget
dotnet run --project src/BudgetFoyer.Web
```

Ouvrez ensuite `http://localhost:5080` dans le navigateur Windows.

Les graphiques (donut des dépenses, courbe des soldes sur 12 mois) sont rendus en SVG côté serveur, sans bibliothèque JavaScript.
