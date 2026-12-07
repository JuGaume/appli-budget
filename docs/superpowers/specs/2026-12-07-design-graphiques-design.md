# Budget foyer — design plus propre et graphiques (conception)

## Intention
En ouvrant l'appli, le couple veut **comprendre d'un coup d'œil le solde de chaque compte et où part l'argent**, sans lire de tableau. L'appli doit aussi avoir un **aspect plus propre** partout (aujourd'hui : Bootstrap par défaut, 10 onglets, surtout des tableaux).

## Objectifs
- Accueil refait selon la maquette **A — Cartes et anneau** (https://claude.ai/artifact/PYu9y8DodrRSNXxYf7cn2Z, artboard « A »), choisie par l'utilisateur.
- Un style commun appliqué à toutes les pages.
- Une **courbe des soldes sur 12 mois** dans le Prévisionnel (demandée par l'utilisateur).

## Non-objectifs
- Changer les calculs, les règles de saisie ou les données (rien ne bouge en base).
- Nouvelles pages, mode sombre, animations, filtres ou zoom sur les graphiques.

## Anti-objectifs
- Un graphique qui montre un autre chiffre que le tableau ou la carte à côté (les graphiques lisent les mêmes calculs que les pages actuelles).
- Une appli qui dépend d'internet pour s'afficher (police, scripts, styles : tout est servi en local).

## Contraintes
- Socle inchangé : .NET 10, Razor Pages, EF Core SQLite, htmx, Bootstrap, xUnit. Aucune bibliothèque nouvelle.
- Police **Inter** copiée dans `wwwroot` (fichiers woff2 + licence OFL), pas de Google Fonts au chargement.
- Textes en français, montants via `Fr.Money`.
- Les tests existants qui vérifient des textes de page restent verts ou sont ajustés sans perdre ce qu'ils vérifient.

## Approches
- Graphiques — **A. dessinés par le serveur en SVG dans la page (choisie)** : aucune dépendance, hors ligne, instantané, testable ; bulle au survol via `<title>` SVG. B. Chart.js en local : animations et légendes cliquables, mais une bibliothèque de plus, rendu après JavaScript, tests plus durs. C. barres en CSS seul : ni anneau ni courbe, écartée.
- Style — on **garde Bootstrap** et on ajoute une couche de personnalisation (variables CSS de Bootstrap 5 + quelques classes), plutôt que de le remplacer.

## Conception (choix de l'utilisateur : maquette A, courbe au Prévisionnel, approche A ; le reste est [mon choix])

### Style commun [choix]
- Fond gris clair `#F6F7F9`, blocs blancs à bord `#E4E7EC` et coins arrondis 16 px, texte `#1C1E24`, gris secondaire `#5B6170`, accent bleu `#2F5BEA`, vert `#0F7A4F` (hausse), rouge `#B42318` (baisse).
- Palette des catégories (dans l'ordre des catégories par Id, puis on boucle) : `#2F5BEA`, `#14A39A`, `#E8873A`, `#7B5CD6`, `#6B7A99`, `#D65C8F`, `#C9A227`.
- Couleurs des comptes (cartes, courbe) : Commun `#2F5BEA`, A `#E8873A`, B `#14A39A`.
- Tableaux, formulaires et boutons existants passent dans ce style via la couche CSS ; leur contenu ne change pas.

### Menu [choix]
Barre blanche en haut : « Budget foyer », puis **Accueil**, **Comptes ▾** (Compte commun, Compte de A, Compte de B), **Dépenses ▾** (habituelles, exceptionnelles, totaux réels), **Revenus**, **Contributions**, **Prévisionnel** ; **Profils** à droite. Entrée active surlignée. Sur téléphone, le menu se replie (bouton menu Bootstrap) et les blocs s'empilent.

### Accueil [maquette A]
- Titre du mois, boutons « ← mois précédent » / « mois suivant → ». La navigation recharge seulement le contenu via **htmx** (la page reste utilisable sans JavaScript : liens normaux).
- **Trois cartes de solde** : solde de fin de mois de chaque compte (« — » si pas encore démarré, astérisque et note si pas de solde de départ, comme aujourd'hui) et **variation du mois** = solde fin − solde début, en vert si ≥ 0, rouge sinon [choix]. Chaque carte mène à la page du compte.
- **Bandeau d'équilibrage** : la phrase actuelle (y compris « (prévisionnel) » et « Aucune contribution saisie »).
- **« Où part l'argent »** : anneau des **dépenses du foyer** du mois (même total que la vue foyer actuelle : compte commun + dépenses perso du foyer), une part par catégorie au total non nul, total au centre, légende avec montants. Mois sans dépense : « Aucune dépense ce mois-ci » à la place de l'anneau. Survol d'une part : bulle « Catégorie : montant (xx %) ».
- **« Le mois en bref »** : revenus du foyer, dépenses du foyer, reste (vert/rouge).
- Lien « Voir le détail par catégorie » : le tableau détaillé actuel reste sur l'accueil, replié par défaut (dépliable) [choix].

### Prévisionnel
- Au-dessus du tableau actuel (gardé tel quel), une **courbe des soldes de fin de mois des trois comptes sur les 12 mois affichés**, légende avec les couleurs des comptes, axe des mois en abrégé français, graduations en euros.
- Un compte pas encore démarré n'a pas de point sur ces mois ; sa ligne commence au premier mois disponible. Survol d'un point : bulle « Compte — mois : montant ».

### Graphiques [choix]
- Calcul de la géométrie (angles de l'anneau, points et échelle de la courbe) dans une classe testable séparée des pages ; les pages ne font que poser le SVG.
- SVG accessible : `role="img"` et `aria-label` résumant le contenu ; les chiffres restent aussi lisibles en texte à côté (légende, cartes, tableau).

## Laissé au constructeur
Découpage des fichiers CSS et des partiels Razor, noms internes, mise en page fine, nombre exact de graduations, comportement exact du repli du tableau détaillé.

## Précisions (issues de la relecture, toutes [choix])
- **« Le mois en bref »** : reste = revenus du foyer − dépenses du foyer (le « Solde » actuel de l'accueil), sans lien avec les soldes des comptes.
- **Anneau et montants négatifs** : une part par catégorie dont le total du mois est **> 0** ; le total au centre et les pourcentages portent sur la somme de ces parts. Une catégorie à total négatif (remboursement saisi en réel) n'a pas de part mais reste dans la légende avec son montant ; dans ce cas une ligne « Total du foyer : X » sous la légende rappelle le vrai total.
- **Couleur d'une catégorie** : indexée sur la liste de toutes les catégories triées par Id (pas seulement celles du mois), pour qu'une catégorie garde sa couleur d'un mois à l'autre.
- **Navigation htmx** : les liens de mois gardent leur `href` (`?month=`) et portent `hx-get` (même URL), `hx-select` et `hx-target` sur le bloc de contenu de l'accueil, `hx-swap="outerHTML"`, `hx-push-url="true"` (l'adresse, le rafraîchissement et le bouton retour restent justes). Pas de gestionnaire spécial côté serveur : la page complète est renvoyée et htmx n'en garde que le bloc.
- **Variation du mois** : affichée seulement pour un compte démarré ; = solde fin − solde début du mois (`Closing − Opening`, l'ouverture valant 0 le premier mois d'un compte sans solde de départ). Compte non démarré : « — » et pas de variation.
- **Courbe du Prévisionnel** : les 12 lignes du prévisionnel (soldes fin de mois des trois comptes, `null` = pas de point). L'axe vertical couvre toujours 0, le minimum et le maximum des points, avec une marge ; données plates : ±100 € autour de la valeur ; un seul point : un point sans ligne ; une ligne continue depuis le premier mois disponible (un compte démarré n'a jamais de trou ensuite). Ligne de zéro marquée si des soldes sont négatifs.
- **Menu** : « A » et « B » désignent les prénoms des profils (« Compte de {prénom} »). Une entrée à sous-menu est surlignée quand une de ses pages est ouverte (y compris `/Comptes?account=…`).
- **Tests existants** : l'accueil garde un titre de section accessible « Soldes de fin de mois » (visible ou visuellement masqué) ; ailleurs, les assertions peuvent viser le nouveau contenu tant qu'elles vérifient les mêmes chiffres et phrases.
- **Police** : Inter en police variable woff2 (latin), récupérée une fois depuis le registre npm (`@fontsource-variable/inter`) et copiée dans `wwwroot/lib/inter` avec sa licence OFL ; repli `system-ui` si le fichier manque.
- **Maquette en texte** (pour qui ne peut pas l'ouvrir) : barre de menu blanche ; titre « Décembre 2026 » à gauche et boutons mois à droite ; rangée de trois cartes égales (Compte commun, Compte de A, Compte de B : libellé gris 13 px, solde 30 px gras, variation 13 px colorée) ; bandeau bleu clair d'équilibrage ; rangée de deux blocs : « Où part l'argent » (anneau 200 px, épaisseur 26 px, total au centre, légende à droite) et « Le mois en bref » (trois lignes, filet, lien vers le détail).
