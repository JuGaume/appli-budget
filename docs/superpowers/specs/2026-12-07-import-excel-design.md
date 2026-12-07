# Import Excel des dépenses habituelles (conception courte)

## Intention
Remplir l'appli **une seule fois au départ** à partir d'un tableau Excel que le couple a déjà, au lieu de saisir les dépenses habituelles une par une. L'appli fournit un modèle à télécharger, à respecter, puis importe le fichier rempli.

## Objectifs / non-objectifs
- Objectif : modèle `.xlsx` téléchargeable, import qui ajoute toutes les lignes valides en une fois, erreurs claires par ligne.
- Non-objectifs : mise à jour ou synchronisation de dépenses existantes, export, import d'autres données (revenus, contributions…), CSV.
- Anti-objectif : un import à moitié fait. Soit tout le fichier passe, soit rien n'est enregistré.

## Contraintes
- Tout reste local : le fichier ne quitte pas le PC, aucun service en ligne.
- Bibliothèque ajoutée : **ClosedXML** (MIT), seule dépendance nouvelle.
- Mêmes règles que la saisie manuelle (montant à 2 décimales max, catégories existantes, périodes 1/3/12 mois, compte, case foyer ignorée pour le compte commun).

## Approches
- **A. Fichier Excel `.xlsx` avec modèle à listes déroulantes — choisie.** Seule approche qui donne un vrai modèle à respecter ; coût : ClosedXML.
- B. CSV : pas de bibliothèque, mais séparateurs et accents abîmés par Excel en français, pas de listes déroulantes.
- C. Copier-coller dans une zone de texte : fragile, pas de modèle.

## Conception (choix de l'utilisateur : A, import unique, tout ou rien ; le reste est [mon choix])
- **Où** : page « Dépenses habituelles », deux boutons « Télécharger le modèle » et « Importer un fichier Excel ».
- **Modèle** [choix] : feuille « Dépenses habituelles » avec, ligne 1, les en-têtes exacts :
  `Libellé | Catégorie | Montant | Période | Début | Fin | Compte | Dépense du foyer`
  puis une ligne d'exemple (à effacer). Listes déroulantes (validation Excel) : Catégorie = catégories de l'appli ; Période = Mensuelle / Trimestrielle / Annuelle ; Compte = Commun / prénom A / prénom B ; Dépense du foyer = Oui / Non. Les listes sont dans une feuille masquée « Listes ». Colonnes Début/Fin au format mois (`mm/aaaa`).
- **Lecture** [choix] :
  - En-têtes de la ligne 1 obligatoires et dans cet ordre ; sinon « Ce fichier ne suit pas le modèle. Téléchargez le modèle et recopiez-y vos données. »
  - Lignes entièrement vides ignorées ; la ligne d'exemple n'est pas spéciale (l'effacer est à l'utilisateur, le récapitulatif la montre).
  - Montant : nombre > 0, 2 décimales max. Début : obligatoire, date Excel ou texte `mm/aaaa` ou `aaaa-mm` (on garde le mois). Fin : facultative, ≥ Début. Catégorie, Période, Compte : valeur exacte d'une liste (sans tenir compte des majuscules ni des espaces autour). Dépense du foyer : Oui/Non, vide = Non ; forcée à Non pour Commun.
  - Limites : fichier ≤ 1 Mo, ≤ 500 lignes ; fichier illisible ou non `.xlsx` → message en français.
- **Déroulé** [choix] : envoi du fichier → vérification complète.
  - Erreurs → liste « Ligne N : … » (numéro de ligne Excel), rien n'est enregistré.
  - Sinon → récapitulatif (tableau des dépenses prêtes, avec la mention « déjà présente » si une dépense habituelle porte déjà le même libellé) et bouton « Importer N dépenses ». La confirmation revérifie côté serveur avant d'enregistrer, en une seule transaction.
- **Après** : retour à la liste avec « N dépenses importées ».

## Laissé au constructeur
Comment les lignes vérifiées passent de l'étape récapitulatif à la confirmation (champ caché, réenvoi…), à condition que la confirmation revérifie ; mise en page ; découpage du code (lecture du fichier séparée de la page et testable seule).
