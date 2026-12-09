# Budget foyer — comptes commun et perso (conception)

## Intention
Le couple paie la plupart des dépenses du foyer depuis un **compte commun**, alimenté chaque mois par une **contribution** de chacun. Chacun a aussi son **compte perso** (revenus, contribution versée, dépenses personnelles). L'application doit montrer ces trois comptes mois par mois, et calculer qui doit combien à l'autre.

## Règles décidées par l'utilisateur
- Les revenus restent tels quels (un revenu appartient à A ou à B et alimente son compte perso).
- Les **contributions** alimentent le compte commun et sortent du compte perso du profil.
- Les **dépenses habituelles** sont, par défaut, prélevées sur le compte commun.
- On suit les **dépenses perso** de chacun (habituelles et exceptionnelles) pour connaître le solde de son compte.
- **Partage égal des contributions** : l'écart entre les contributions de A et de B se rembourse à moitié (calcul actuel conservé).
- Un **versement exceptionnel** sur le compte commun est **exclu** de ce partage (aucun remboursement attendu).
- Une **dépense du foyer payée depuis un compte perso** est toujours remboursée à moitié par l'autre.

## Approches
- **A. Rattacher chaque élément à un compte (choisie).** Champ « Compte » sur les dépenses, onglets de consultation par compte, solde de départ par compte. Garde le budget prérempli et la saisie légère.
- B. Relevé de mouvements datés façon banque : précis mais lourd, abandonne le budget prérempli.
- C. Écrans séparés par compte : triple les pages, perd la vue foyer.

## Conception (choix de l'utilisateur, puis mes choix signalés « [choix] »)

### Données
- `enum Account { Common = 0, A = 1, B = 2 }` dans Core.
- `RecurringExpense` et `ExceptionalExpense` gagnent `Account Account` (défaut `Common`) et `bool IsHousehold` (« dépense du foyer »). `IsHousehold` n'a de sens que pour `A`/`B` ; pour `Common` il est toujours vrai. [choix]
- `Contribution` gagne `decimal Extra` (défaut 0) : « Versement exceptionnel (hors partage) » du membre ce mois-là. [choix : un champ par membre et par mois plutôt qu'une table à part]
- Nouvelle entité `AccountOpening { Account (unique), YearMonth Month, decimal Balance }` : solde au **début** du mois indiqué. [choix]
- `CategoryActual` (totaux réels) reste attaché au **compte commun** uniquement. [choix]
- Migration EF ajoutée (pas de modification des migrations existantes) ; les données existantes passent en `Account = Common`, `Extra = 0`.

### Calculs (Core, fonctions pures testées)
Pour un mois M :
- **Compte commun** : entrées = Σ (contribution effective + Extra) de A et B ; sorties = pour chaque catégorie, `Réel ?? (Prévu + Exceptionnel)` calculé sur les seules dépenses `Common`.
- **Compte de A** (idem B) : entrées = revenus actifs de A + remboursement reçu ; sorties = contribution effective + Extra de A + dépenses habituelles et exceptionnelles `Account = A` (foyer ou non) + remboursement versé.
- **Solde** d'un compte : à partir de son `AccountOpening` (ou 0 au mois en cours si aucun solde de départ n'est saisi — révisé le 2026-12-09 à la demande de l'utilisateur : on ne reconstitue pas le passé), solde(M) = solde(M−1) + entrées(M) − sorties(M). Avant le mois de départ : non affiché.
- **Équilibrage du mois** : `d = (effA − effB)/2 + (foyerA − foyerB)/2`, où `eff` = contribution effective **sans** Extra et `foyer` = Σ dépenses `IsHousehold` payées depuis le compte perso du membre ce mois. `d > 0` → B doit `d` à A ; `d < 0` → A doit `|d|` à B. Arrondi au centime. Le remboursement est supposé effectué dans le mois : il apparaît en entrée/sortie des comptes perso. [choix]

### Écrans
- Nouveaux onglets **« Compte commun »**, **« Compte de <prénom A> »**, **« Compte de <prénom B> »** : pour le mois choisi (navigation mois précédent/suivant comme ailleurs), lignes d'entrées et de sorties, solde de début et de fin ; formulaire « Solde de départ » (mois + montant).
- **Dépenses habituelles** et **Dépenses exceptionnelles** : champ « Compte » (Commun / prénom A / prénom B, défaut Commun) et case « Dépense du foyer (remboursée à moitié) » visible si compte perso. Les listes affichent le compte. [choix : un seul écran de saisie pour tous les comptes]
- **Contributions** : champ « Versement exceptionnel (hors partage) » par membre.
- **Tableau de bord** : garde la vue foyer (dépenses `Common` + dépenses perso `IsHousehold`), revenus, solde, et la phrase d'équilibrage avec la nouvelle formule ; ajoute les soldes de fin de mois des trois comptes. [choix]
- **Prévisionnel** : ajoute une colonne de solde par compte. [choix]

### Précisions (issues de la relecture, toutes [choix])
- **Totaux réels et vue foyer** : un total réel remplace seulement la part *compte commun* de sa catégorie ; les dépenses perso « du foyer » s'ajoutent par-dessus dans la vue foyer du tableau de bord.
- **Mois futurs (prévisionnel, soldes)** : un mois sans ligne de contribution pour un membre reprend le dernier montant prévu d'un mois antérieur (même règle que le préremplissage actuel), `Extra = 0`. La colonne « Cumul » actuelle est conservée à côté des soldes de comptes.
- **Chaîne des soldes** : par compte, depuis son solde de départ ; sans solde de départ, depuis le mois en cours (ou le premier mois suivant où ce compte a un mouvement), à partir de 0. Calcul à la volée du mois de départ jusqu'au mois affiché (ou jusqu'à la fin des 12 mois du prévisionnel). Saisir un nouveau solde de départ remplace l'ancien ; les mois antérieurs ne sont pas affichés.
- **Remboursement sans contribution** : un membre sans ligne de contribution compte pour 0 (comme aujourd'hui). Le remboursement est passé dans les comptes perso dès qu'il est non nul. « Aucune contribution saisie » ne s'affiche que s'il n'y a ni contribution ni dépense perso du foyer ce mois-là.
- **Dépense au compte commun** : `IsHousehold` est considéré vrai à la lecture quand `Account = Common`, quelle que soit la valeur stockée ; la case n'est pas affichée pour le compte commun.

### Hors périmètre
Relevé bancaire daté, rapprochement avec la banque, import, comptes supplémentaires (épargne…), partage autre que 50/50.

### Laissé au constructeur
Mise en page des onglets, noms internes, découpage des fonctions de calcul, texte exact des libellés secondaires.
