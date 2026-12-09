# Gestion des catégories — conception courte

**Pourquoi :** les 7 catégories par défaut sont trop peu nombreuses ; beaucoup de dépenses
réelles (prêt voiture, taxe foncière, téléphone, bébé, banque…) finissent dans « Autre ».

**Objectif :** une page « Catégories » (menu Dépenses) pour ajouter, renommer et supprimer.

## Décisions (validées par l'utilisateur)
- **Ajouter** : nom obligatoire (espaces retirés), unique sans tenir compte de la casse.
- **Renommer** : mêmes règles ; les dépenses suivent (elles référencent l'Id).
- **Supprimer** :
  - catégorie inutilisée : suppression directe ;
  - catégorie utilisée (dépenses habituelles, exceptionnelles, totaux réels) : choisir une
    catégorie de destination, ses éléments y sont déplacés puis elle est supprimée.
    Totaux réels du même mois dans les deux catégories : montants additionnés [choix].
  - on garde toujours au moins une catégorie [choix].
- **Graine** : les catégories par défaut ne sont créées que si la table est vide
  (sinon un renommage ou une suppression serait annulé au redémarrage).
- Couleurs du graphique : inchangées (position par Id, 7 couleurs qui se répètent).

## Approches
- Page dédiée avec formulaires simples (retenue) — cohérente avec les autres pages.
- Édition directe dans les listes déroulantes des dépenses — écartée : mélange deux tâches.

## Hors périmètre
Sous-catégories ; création automatique des catégories inconnues à l'import Excel.
