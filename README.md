# Jellyfin Top 10

Plugin expérimental autonome pour Jellyfin 12.4 (Jellyfin Web). Aucun Python, clé API, compte dédié, JavaScript Injector ou autre plugin requis sur le serveur.

## Installation

1. Vérifier que le workflow « Build, verify and publish Jellyfin plugin » dans Actions est vert. Il compile le DLL, teste le moteur de classement, démarre un vrai serveur Jellyfin 12.4 dans Docker pour vérifier l'injection du script et le blocage de l'API sans authentification, puis publie le ZIP et remplit le manifest. Si un test échoue, il ne publie pas la version. La version 1.2 exige également un test Chromium avec authentification, affichage de la section et rechargement. Une session réelle de lecture et les thèmes tiers ne sont pas encore couverts. Ne pas installer si les tests ont échoué.
2. Copier l'URL `https://raw.githubusercontent.com/Ahanniet06/jellyfin-top10/main/manifest.json` dans Tableau de bord → Plugins → Dépôts. Installer « Top 10 » dans Catalogue, puis redémarrer Jellyfin. Recharger le navigateur si nécessaire.

## Fonctionnement

Le plugin écoute les événements de lecture après son installation. Un film est compté après dix minutes de progression réelle dans une même session, une seule fois par utilisateur sur une fenêtre glissante de sept jours. Le classement départage les égalités par date de visionnage la plus récente. Il n'importe pas le passé. Les données restent dans `top10-watches.json` dans le dossier de données Jellyfin. L'API est authentifiée et filtre les films selon les permissions de l'utilisateur. La page affiche jusqu'à dix films, ou un message si aucun n'est classé. Une actualisation du classement est demandée toutes les minutes tant que la page d'accueil est ouverte. Compatible visuellement avec le thème existant en principe; non testé avec ElegantFin.

L'injection est faite en mémoire sur la réponse HTML, sans modifier `index.html`. Les applications natives TV ne sont pas prises en charge. La compatibilité avec d'autres versions de Jellyfin n'est pas affirmée. Pour désactiver, désinstaller le plugin et redémarrer Jellyfin.

## État de validation

Le workflow doit réussir avant qu'une URL d'installation soit utilisable. `manifest.json` garde la dernière version publiée tant que la nouvelle version n'a pas passé les tests. La version 1.0.0.0 destinée à Jellyfin 10.11.11 reste dans les releases mais ne doit pas être installée sur Jellyfin 12.4. En cas d'échec, consulter les logs GitHub Actions.
