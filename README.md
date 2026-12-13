# Jellyfin Top 10

Plugin expérimental autonome pour Jellyfin 12.4 (Jellyfin Web). Aucun Python, JavaScript Injector ou autre plugin requis. Popularité et visionnages locaux restent sans clé API ; les tendances exigent un jeton de lecture TMDB.

## Installation

1. Vérifier que le workflow « Build, verify and publish Jellyfin plugin » dans Actions est vert. Il compile le DLL, teste le moteur de classement, démarre un vrai serveur Jellyfin 12.4 dans Docker pour vérifier l'injection du script et le blocage de l'API sans authentification, puis publie le ZIP et remplit le manifest. Si un test échoue, il ne publie pas la version. La version 1.2 exige également un test Chromium avec authentification, affichage de la section et rechargement. Une session réelle de lecture et les thèmes tiers ne sont pas encore couverts. Ne pas installer si les tests ont échoué.
2. Copier l'URL `https://raw.githubusercontent.com/Ahanniet06/jellyfin-top10/main/manifest.json` dans Tableau de bord → Plugins → Dépôts. Installer « Top 10 » dans Catalogue, puis redémarrer Jellyfin. Recharger le navigateur si nécessaire.

## Popularité TMDB (1.3)

Par défaut, le plugin traite en flux l'export GZIP public TMDB des films (sans compte ni clé API), publié vers 8 h UTC. Seuls les identifiants TMDB des films de la médiathèque sont retenus. Le score de popularité TMDB n'est pas le nombre de visionnages. Les titres sans identifiant et les entrées adult/video sont ignorés. Les utilisateurs ne voient que les films autorisés. Le classement précédent reste disponible si le téléchargement échoue. Aucun export complet n'est enregistré : seul `top10-popularity.json` est conservé, remplacé atomiquement après succès; le temporaire est supprimé. Source : https://developer.themoviedb.org/docs/daily-id-exports.

Tableau de bord → Plugins → Top 10 : nombre de films (5–50), titre, choix de la source (popularité, tendances jour, tendances semaine, local), actualisation quotidienne activable et heure UTC (9 par défaut), bouton Actualiser maintenant, date et nombre de correspondances. La première actualisation se déclenche au démarrage si nécessaire; les nouveaux films entrent dans le classement à la prochaine actualisation. La mise à jour est asynchrone sur le serveur Jellyfin et ne bloque pas la page d'accueil.

## Tendances TMDB (1.4)

Sélectionner Tendances jour ou Tendances semaine et coller le **API Read Access Token** depuis https://www.themoviedb.org/settings/api dans les paramètres administrateur. Le jeton est conservé en clair dans un fichier privé du dossier de données Jellyfin (droits 0600 sous Unix, droits du dossier sous Windows), jamais dans le manifest ou les réponses API. Le champ vide conserve le jeton, la case de suppression le retire. Utiliser HTTPS pour les réglages distants.

Le serveur interroge /3/trending/movie/day ou /3/trending/movie/week, jusqu'à 30 pages (environ 600 entrées), toutes les 6 heures si l'actualisation automatique est activée. L'ordre des résultats TMDB est conservé, sans tri sur popularity ni remplissage artificiel. Seuls les films correspondants et autorisés sont présentés ; il peut donc y en avoir moins que le nombre demandé. Caches séparés, remplacement atomique, dernière réussite conservée en cas d'erreur HTTP. Les requêtes réelles nécessitent un jeton valide ; CI teste les réponses simulées et la configuration serveur, pas le service externe avec un vrai jeton.

This product uses the TMDB API but is not endorsed or certified by TMDB.

## Classement local (facultatif)

Le plugin écoute les événements de lecture après son installation. Un film est compté après dix minutes de progression réelle dans une même session, une seule fois par utilisateur sur une fenêtre glissante de sept jours. Le classement départage les égalités par date de visionnage la plus récente. Il n'importe pas le passé. Les données restent dans `top10-watches.json` dans le dossier de données Jellyfin. L'API est authentifiée et filtre les films selon les permissions de l'utilisateur. La page affiche jusqu'au nombre configuré de films, ou un message si aucun n'est classé. Depuis la version 1.3.1, le classement est préchargé et gardé en mémoire pendant 60 secondes pour la session authentifiée, y compris entre les pages. Le cache est invalidé si la session change ou après enregistrement des réglages. Depuis la version 2.0, les métadonnées minimales du dernier classement sont aussi conservées dans sessionStorage (même onglet, maximum 2 minutes), associées à une empreinte SHA-256 de la session, jamais au jeton brut. À chaque rechargement le serveur est reconsulté en arrière-plan ; le cache est effacé au changement de session ou en cas de refus d'authentification. Les requêtes périodiques sont suspendues lorsque l'onglet est masqué. La version 2.0 réutilise le générateur de cartes, le conteneur et le scroller Jellyfin quand une section native de films expose un rendu compatible. Sinon, le rendu autonome reste disponible. Les rangs Netflix restent personnalisés. Le serveur conserve temporairement les candidats TMDB triés (2 minutes ou jusqu'à un nouveau snapshot) mais réapplique les permissions à chaque requête. Le thème ElegantFin et une médiathèque réelle ne sont pas couverts par le test automatisé.

L'injection est faite en mémoire sur la réponse HTML, sans modifier `index.html`. Les applications natives TV ne sont pas prises en charge. La compatibilité avec d'autres versions de Jellyfin n'est pas affirmée. Pour désactiver, désinstaller le plugin et redémarrer Jellyfin.

## État de validation

Le workflow doit réussir avant qu'une URL d'installation soit utilisable. `manifest.json` garde la dernière version publiée tant que la nouvelle version n'a pas passé les tests. La version 1.0.0.0 destinée à Jellyfin 10.11.11 reste dans les releases mais ne doit pas être installée sur Jellyfin 12.4. En cas d'échec, consulter les logs GitHub Actions.

## 2.0.1 — stable section placement

The ranking is inserted after the first native home section, excluding Featured and Top 10 itself. Updates replace the existing row in place, and the cold-load skeleton uses the same card footprint. The browser test inserts and removes a synthetic Featured banner to check ordering. An empty ranking may still shrink after loading; the real simultaneous plugins and third-party themes require further validation.

## 2.1 — Uniflix Discover

Une rangée de 16 films maximum, immédiatement sous le Top 10, sans nouveau dépôt ni clé API. La sélection est stable par utilisateur et par créneau de six heures (heure locale du navigateur), avec des thèmes saisonniers, horaires, genres déjà visionnés, décennies, notes et une sélection générique. Les films déjà vus sont exclus tant qu'il reste des films non vus. Les permissions Jellyfin sont réappliquées à chaque requête. Le navigateur conserve un cache de session de deux minutes, revalide au rechargement et évite les requêtes en onglet masqué. Les thèmes insuffisamment représentés sont ignorés. Les cartes natives sont utilisées lorsque compatibles, sinon un carrousel de secours. La première version ne dépend pas de l'actualité externe ni de données météo. La rubrique est incluse automatiquement dans Top 10 2.1.0.0 ; les applications TV natives ne sont pas couvertes.

## 2.1.1 — Discover native cards

Discover accepts overflowPortraitCard as well as portraitCard and mixedPortraitCard from Jellyfin's native renderer. The fallback uses Jellyfin's standard card classes and portrait padding instead of fixed dimensions. Generic theme CSS controls card dimensions, corners and text. Native renderer discovery is retried when the home finishes loading. Browser CI checks generic width and border-radius overrides; third-party themes and every Jellyfin Web layout are not exhaustively tested. Top 10 numbered posters remain unchanged.

## 2.1.2 — Discover horizontal alignment

Preserves the native `emby-scroller` class on both the native and fallback Discover scroller. This class supplies the standard responsive left/right page gutters; no fixed pixel margin is introduced. CI checks the horizontal gutters against the section heading.

## 2.2 — Daily Discover

One editorial row per user and local calendar day (midnight in the browser's timezone). Up to 16 films; generated categories from actors, directors, production countries, genres, years and decades; keyword themes, ratings, runtime, seasonal events and viewing history. Themes require up to six eligible films. The selection is persisted per user in `discover-history` under Jellyfin's data directory, with 30 dates retained; the last 14 titles and seven days of film IDs are avoided when alternatives exist. Current library permissions are reapplied on every response. Newly watched movies can remain in the current day's locked selection until tomorrow. Missing metadata limits the possible themes; no external TMDB calls, awards, birthdays or film-similarity engine. Existing native card styling and scroller gutters are unchanged.

## 2.3 — Three daily Discover rows

Up to three consecutive native-style rows, 16 movies each, with distinct titles and no duplicated film IDs across rows. The engine prefers different category families and avoids recent themes and films where possible. Same daily persistence, with migration from single-row history. Smaller libraries may produce fewer rows. All rows renew at local midnight; rendering preserves native margins and CSS classes.

## 3.0 — Home section ordering

The existing Home settings selectors include Top 10 and Discover 1–3. The native preference API stores the selected slots as custom preferences with safe None placeholders. The Web script renders the rows beside the matching native slots. Existing users keep the previous default placement until choosing a plugin section. Featured is not changed. Other clients without the injected Web script show the native None placeholders, not custom rows. Duplicate choices use the first configured slot. Choices are per user for the emby Web preference client.

## 3.1 — Server default home order

Admin Top 10 settings include ten default slots and an explicit, confirmed Apply to all button. Default users inherit changes; personalized accounts keep their order until a global reset. A persisted layout revision invalidates older custom orders on their next preference read; outdated preference writes cannot restore a previous revision. Users can personalize again after refreshing. Featured remains independent. Open clients should reload after an admin reset. Native clients without the injected Web script show only native sections.

## 3.1.1 — Readable card titles

Long film titles wrap within Top 10 native cards and Discover cards instead of scrolling or clipping. Carousel scrolling and native card widths stay unchanged. Admin controls also wrap long labels on narrow screens.

## Plugin artwork (3.1.2.0)

Uniflix suite artwork is built from `src/plugin.svg`, rendered to a 900×600 PNG, included in the ZIP and advertised by the repository manifest's `imageUrl`. The plugin's GUID and functionality are unchanged.
