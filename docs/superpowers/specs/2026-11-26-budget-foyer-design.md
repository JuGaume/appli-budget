# Budget foyer — conception (étape 1)

Outil web **local** pour gérer le budget mensuel d'un couple et faire les comptes entre les deux.

## Principes validés
- Tout est payé depuis un **compte commun**. Pas d'import bancaire : saisie manuelle.
- Budget mensuel = **dépenses habituelles** (préremplies, récurrentes) + **dépenses exceptionnelles** (saisies, facultatives).
- **Totaux réels facultatifs** par catégorie et par mois (courses, etc.) : s'il est saisi, il remplace le prévu de cette catégorie.
- Partage **50/50**. Chacun verse une **contribution** mensuelle au compte commun ; l'écart est réglé par un virement d'équilibrage : `(contribA − contribB) / 2` de celui qui a le moins versé vers l'autre.
- **Prévisionnel sur 12 mois** : revenus, dépenses prévues, solde mensuel et cumulé.
- Données **locales uniquement** (SQLite). **Sauvegardes chiffrées** déposées dans un dossier synchronisé vers Google Drive. Aucun hébergement en ligne.
- Deux comptes utilisateur ; accès par le réseau local.
- Montants en euros, `decimal`, arrondis au centime. Interface en français.

## Stack
.NET 10, ASP.NET Core Razor Pages + API minimales, EF Core 10 (SQLite ; SQL Server reporté), xUnit.

## Hors périmètre (étapes ultérieures)
Documents et prévisionnel avancé (étape 2), classement de documents (3), patrimoine (4), SQL Server.
