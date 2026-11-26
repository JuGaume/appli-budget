# Budget Foyer

Application web de budget pour un couple, en français.
Suivi des comptes, des dépenses et des revenus du foyer.
Construite avec .NET 10, Razor Pages, EF Core et SQLite.
Authentification via ASP.NET Core Identity.
Structure : Core (domaine), Data (persistance), Web (interface), Tests.

## Fonctionnement

- Accès sur le réseau local en HTTP (`http://0.0.0.0:5080`, fixé par `ASPNETCORE_URLS` dans le service systemd) ; jamais exposée sur Internet.
- Base SQLite créée et migrée automatiquement au démarrage.
- Sauvegardes chiffrées (AES-256-GCM) dans un dossier local, synchronisable avec Google Drive via rclone.

## Déploiement

Voir le guide complet : [docs/deploiement.md](docs/deploiement.md) (installation sur un portable Linux,
service systemd, pare-feu, sauvegardes, restauration, mise à jour).

## Développement

```bash
dotnet run --project src/BudgetFoyer.Web   # http://localhost:5080
dotnet test                                # lance tous les tests
```
