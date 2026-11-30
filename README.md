# KeyStats

KeyStats mesure la frappe réelle au clavier sous Windows (disposition AZERTY) : vitesse pendant les vraies sessions d'écriture, fautes de frappe corrigées et leur coût, rythme par paire de lettres, raccourcis, touches les plus utilisées, activité par application et par heure. Un agent très léger tourne en permanence et enregistre ; un tableau de bord s'ouvre à la demande pour consulter les statistiques.

## Vie privée

- Les données restent sur la machine locale. Aucun envoi réseau, aucun port ouvert : le tableau de bord sert sa page depuis la mémoire, sans serveur, et aucune bibliothèque n'est chargée depuis Internet.
- Le texte tapé et les titres de fenêtres ne sont jamais écrits en clair, ni dans la base, ni dans un journal ou un fichier temporaire, sauf export touche par touche demandé explicitement (voir plus bas). Ils sont chiffrés (AES-256-GCM, clé dérivée par ECDH). L'agent ne détient que la clé publique : il peut chiffrer, jamais relire. La clé privée n'existe en clair que dans la mémoire du tableau de bord, après Windows Hello ou la phrase de secours, et elle est effacée au verrouillage et à la fermeture.
- Les statistiques agrégées (vitesses, compteurs par touche, fautes par paire de lettres) sont stockées en clair : ce sont des compteurs et des durées, pas le texte.
- Les frappes injectées par un logiciel sont ignorées. Les gestionnaires de mots de passe (KeePass, KeePassXC, Bitwarden, 1Password), le bureau à distance et les invites d'identifiants de Windows sont exclus par défaut, applis du Store comprises (jugées sur l'appli hébergée, pas sur `ApplicationFrameHost.exe`), et les champs de mot de passe détectés : seul le nombre de touches y est compté, sans contenu ni analyse.
- Un vidage mémoire du moteur de la page peut contenir la phrase saisie ou du texte déchiffré. Ces rapports ne sont pas envoyés à Microsoft, le tableau de bord interdit leur écriture dans son profil WebView2 et supprime ce qui y serait quand même arrivé. Sur un volume qui ne gère pas les droits d'accès (FAT, certains partages réseau choisis par `--db`), cette interdiction est impossible : le tableau de bord refuse alors de démarrer. Reste hors de portée un vidage du tableau de bord lui-même par le rapport d'erreurs de Windows.

## Configuration requise

- Windows 10 version 2004 (build 19041) ou plus récent, ou Windows 11, sur processeur x64 (les deux programmes sont compilés pour `win-x64`).
- [Runtime WebView2](https://developer.microsoft.com/microsoft-edge/webview2/), déjà présent sur Windows 11 et sur les Windows 10 à jour.
- Pour construire depuis les sources : [SDK .NET 10](https://dotnet.microsoft.com/download) et les outils de compilation C++ de Visual Studio (charge de travail « Développement Desktop en C++ »), exigés par la compilation NativeAOT de l'agent. `install.ps1` vérifie les deux avant de compiler et nomme ce qui manque. Le tableau de bord utilise le runtime .NET 10 fourni par le SDK.
- Windows Hello (visage, empreinte ou code PIN) est facultatif : la phrase de secours suffit.

Aucun droit d'administrateur n'est nécessaire.

## Installation

Depuis la racine du dépôt :

```powershell
powershell -ExecutionPolicy Bypass -File tools\install.ps1
```

Le script compile l'agent (NativeAOT) et le tableau de bord, les copie dans `%LOCALAPPDATA%\Programs\KeyStats\`, inscrit l'agent au démarrage de la session (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`), crée le raccourci « KeyStats » dans le menu Démarrer, puis lance l'agent et ouvre le tableau de bord. Au premier lancement, un assistant configure le chiffrement : phrase de secours, puis Windows Hello si disponible.

Relancer le même script met à jour l'installation. Une compilation ratée laisse l'installation en place. Sinon, le tableau de bord ouvert est fermé et l'agent en cours reçoit l'ordre de s'arrêter après avoir écrit ce qu'il détient ; s'il ne s'arrête pas dans les 15 secondes, il est arrêté de force et les frappes pas encore écrites sont perdues. Les fichiers sont ensuite remplacés. Le dossier de données n'est jamais modifié par l'installation. `-NoStart` installe sans lancer l'agent ni le tableau de bord.

## Désinstallation

```powershell
powershell -ExecutionPolicy Bypass -File tools\uninstall.ps1
```

Le script arrête l'agent et le tableau de bord, retire l'entrée de démarrage, le raccourci et le dossier `%LOCALAPPDATA%\Programs\KeyStats\`. Les données sont conservées dans `%LOCALAPPDATA%\KeyStats\`, ce que le script rappelle : une réinstallation retrouve tout l'historique. Le profil WebView2 (`webview\`) y reste aussi, avec la règle qui refuse au compte l'écriture dans ses dossiers de rapports de plantage ; elle disparaît avec le dossier. Pour les supprimer aussi, après confirmation (`-Force` saute la confirmation) :

```powershell
powershell -ExecutionPolicy Bypass -File tools\uninstall.ps1 -RemoveData
```

Cette suppression est définitive. Un dossier de sauvegarde choisi hors du dossier de données reste en place, de même que la clé Windows Hello créée par l'assistant. `-WhatIf` affiche ce qui serait retiré sans rien modifier.

## Utilisation

### Icône de notification

Windows 11 range les nouvelles icônes dans le menu déroulant de la zone de notification. Pour garder KeyStats visible : Paramètres › Personnalisation › Barre des tâches › Autres icônes de la barre d'état système, puis activer KeyStats. Il est aussi possible de faire glisser l'icône du menu déroulant vers la barre des tâches.

- Clic gauche : pause de 5 minutes, et 5 minutes de plus à chaque clic. L'icône passe en gris avec un badge pause ; l'infobulle donne l'heure de reprise. Le compteur en direct confirme chaque clic pendant 1,5 seconde (« ⏸ 15 min »).
- Clic droit : ouvrir les statistiques (le tableau de bord déjà ouvert revient au premier plan), afficher ou masquer le compteur en direct (choix gardé dans `settings.json`, comme dans Réglages), 5 minutes de pause de plus, pause jusqu'à reprise manuelle, reprise immédiate (pendant une pause), quitter KeyStats.
- Pendant une pause, rien n'est enregistré, ni compteurs ni texte. Le verrouillage de la session et la mise en veille suspendent aussi l'enregistrement, qui reprend au déverrouillage.
- Dans la journée de la page Activité et origine, le temps non observé couvre les pauses (y compris celle en cours), le verrouillage, la veille et les périodes où l'agent ne tournait pas (PC éteint, agent quitté ou arrêté brutalement). Ces dernières sont déduites de la dernière heure où l'agent a écrit en base, réécrite chaque minute.

### Tableau de bord

Le raccourci « KeyStats » du menu Démarrer ouvre le tableau de bord : vue d'ensemble, vitesse, fautes, clavier, rythme, lettres et mots, raccourcis, activité et origine, réglages. Les statistiques s'affichent sans déverrouillage. Quand l'agent est arrêté, l'en-tête l'indique et le bouton « Relancer » démarre l'agent installé sur la même base, sans en lancer un second s'il tourne déjà.

Les filtres de l'en-tête (période, application, clavier) s'appliquent à toutes les statistiques des pages qui les proposent, tables par jour comprises, sauf à la journée minute par minute de la page Activité et origine. La liste des applications ne propose que celles qui ont des statistiques dans la période et sur le clavier choisis, sous le nom du produit lu dans les informations de version de l'exécutable (« Visual Studio Code »), ou sous le nom de l'exécutable sans `.exe` tant que l'agent ne l'a pas lu. Pour les jours d'avant la version 4 du schéma, seules les sessions d'écriture y font figurer une application, jusqu'à un recalcul de l'historique depuis le brut. Les jours enregistrés avant la version 4 du schéma de la base ne gardent que la dimension que leur table portait déjà (le clavier pour les appuis minute par minute) ; un filtre sur une autre dimension les écarte, jusqu'à un recalcul de l'historique depuis le brut. Les taux de faute par touche et des lettres accentuées écartent sous tout filtre les caractères de ces jours-là.

La page Rythme classe les bigrammes mesurés au moins dix fois sans pause selon le gain possible : le nombre de passages multiplié par l'écart entre le délai médian du bigramme et son premier quartile, soit le temps gagné si chaque passage était tapé comme le quart le plus rapide. Les délais sont rangés par cases d'environ 15 % : le premier quartile est rapproché de la médiane d'un quart de case, si bien qu'un bigramme dont tous les délais tiennent dans une case n'a aucun gain possible. Un enchaînement difficile par nature (même doigt, grand écart) mais régulier n'y pèse donc rien. Un second tri, la lenteur anormale, ignore la fréquence : il compare le logarithme du délai médian du bigramme à ceux de tous les délais mesurés sur la période, en écarts types. Un troisième trie par taux de faute.

La page Rythme mesure aussi la régularité de la frappe : un accroc est un arrêt au milieu d'un mot au moins trois fois plus long que l'intervalle médian de la session (400 ms au minimum), une hésitation le même arrêt avant un mot ; les arrêts plus longs que le seuil de pause des réglages (`thresholds.activeGapMs`, 2 secondes par défaut) ne comptent pas. Seules les sessions de prose sont mesurées : le code et les sessions mixtes, où symboles et auto-complétion coupent les mots, n'entrent pas dans la mesure, pas plus que l'écart qui mène à une lettre composée avec une touche morte (ê = ^ puis e), qui couvre deux appuis. L'écart habituel indique de combien les intervalles s'éloignent d'ordinaire de la médiane. Les jours enregistrés avant cette mesure se remplissent par un recalcul de l'historique, qui aligne aussi sur cette règle les jours mesurés avant elle.

Le bouton « Déverrouiller » de l'en-tête ouvre les données chiffrées par Windows Hello ou par la phrase de secours. Une fois déverrouillées, la page Activité et origine affiche les titres de fenêtres (un changement de titre dans une même fenêtre n'est retenu qu'après 2 secondes sans nouveau changement, ce qui évite une entrée par réécriture pour une fenêtre qui affiche un compteur) ; le recalcul de l'historique et l'ajout de Windows Hello dans Réglages le demandent aussi. La clé reste en mémoire jusqu'au bouton « Verrouiller » ou à la fermeture de la fenêtre. La phrase de secours est la seule façon de relire les données si Windows Hello n'est plus disponible (nouvelle machine, réinstallation de Windows) : elle doit être conservée à part.

La page Réglages modifie les applications exclues, les seuils d'analyse, le compteur en direct, le dossier de sauvegarde et la phrase de secours, propose l'export CSV et le recalcul de l'historique. L'export « Détail touche par touche » est la seule écriture en clair de ce qui a été tapé : il n'est proposé que tableau de bord déverrouillé, après un avertissement à accepter, et s'écrit directement dans le dossier choisi, sans fichier intermédiaire. Le fichier n'est pas chiffré ; celui qui l'exporte en a la responsabilité. Dans les exports CSV, les heures sont écrites en ISO 8601, heure locale de l'événement suivie du décalage du fuseau à cet instant (`2026-11-29T14:03:12.481+01:00`) : l'heure répétée du passage à l'heure d'hiver reste distincte. L'export touche par touche garde en plus l'horodatage UTC en millisecondes.

### Compteur en direct

Quand une vraie frappe commence (au moins 12 caractères et 2 espaces en 6 secondes), un petit compteur apparaît dans un coin de la zone de travail de l'écran où se trouve la fenêtre active, à l'écart de la barre des tâches (en bas à droite par défaut) : vitesse en mots par minute, et en caractères par minute en dessous. Après 4 secondes sans frappe, il affiche le bilan de la rafale pendant 3 secondes : vitesse brute et précision, et en dessous la vitesse nette, qui retranche les caractères de la rafale effacés ensuite (effacer un texte tapé avant la rafale ne la fait pas baisser), puis disparaît. Il laisse passer les clics, ne prend jamais le focus et n'apparaît ni dans Alt+Tab ni sur les captures et partages d'écran. Il reste caché quand une application occupe tout l'écran (jeu, vidéo) et en mode présentation. Une pause le cache aussitôt. `liveCounter.enabled` à `false` dans `settings.json` le désactive ; `liveCounter.position` choisit le coin et `liveCounter.opacity` l'opacité, de 20 à 100 % (voir [docs/settings.md](docs/settings.md)).

## Emplacements

| Contenu | Emplacement |
| --- | --- |
| Programmes | `%LOCALAPPDATA%\Programs\KeyStats\` |
| Base de données | `%LOCALAPPDATA%\KeyStats\keystats.db` |
| Réglages | `%LOCALAPPDATA%\KeyStats\settings.json` (voir [docs/settings.md](docs/settings.md)) |
| Sauvegarde | `%LOCALAPPDATA%\KeyStats\backup\keystats.db`, ou le dossier choisi dans Réglages |
| Profil WebView2 | `%LOCALAPPDATA%\KeyStats\webview\` |
| Journal de diagnostic de l'agent | `%LOCALAPPDATA%\KeyStats\agent.log` : heure UTC, événement et code d'erreur ou nom de type, jamais de texte tapé ni de titre ; limité à 64 Kio |

La sauvegarde est une copie miroir de la base, mise à jour une fois par nuit à partir de 3 h, ou à la première occasion si la machine était éteinte. Le texte et les titres y restent chiffrés comme dans la base. Un dossier sur un autre disque ou synchronisé protège contre la perte du disque principal.

Une sauvegarde échouée est retentée une heure plus tard. `agent.log` reçoit `backup-failed` et le type d'exception au premier échec, puis `backup-ok` et le nombre d'échecs à la sauvegarde suivante réussie. Réglages affiche la date de la dernière sauvegarde réussie et, s'il est plus récent, le dernier échec : sa date et sa cause (accès refusé, dossier introuvable, fichier illisible, refus de SQLite), lues dans la clé `backup_failure` de la base, que l'agent efface à la sauvegarde réussie suivante. Si la base refuse cette écriture, `agent.log` reçoit une fois `backup-state-failed` et le type d'exception ; la sauvegarde n'en dépend pas. Après un changement de dossier, cet échec reste affiché jusqu'à la première copie dans le nouveau dossier. Après trois échecs de suite, un miroir que SQLite déclare endommagé est renommé en `keystats.db.<date et heure UTC>.damaged`, par exemple `keystats.db.20261130T171500Z.damaged`, avec son journal s'il en a un (jamais supprimé, il reste chiffré ; chaque miroir écarté garde son propre nom, un écart plus ancien n'est jamais remplacé) et un miroir complet est refait à la vérification suivante ; `agent.log` reçoit `backup-reset damaged`. Avant la première copie dans un dossier, l'agent vérifie qu'il est vide ou qu'il contient déjà un miroir de ces données : une autre base du même nom n'est jamais écrite, la copie est sautée et revue toutes les heures, et `agent.log` reçoit `backup-refused foreign` une fois par dossier ; Réglages affiche alors ce refus comme dernier échec. Un fichier endommagé trouvé là est renommé de la même façon sans être ouvert en écriture. Un `settings.json` refusé, au démarrage ou à la relecture, y laisse `settings-refused start` ou `settings-refused reload`.

## Développement

```powershell
dotnet build KeyStats.slnx -warnaserror
dotnet format KeyStats.slnx --verify-no-changes
dotnet test --project tests/KeyStats.Core.Tests
dotnet test --project tests/KeyStats.Agent.Tests
dotnet test --project tests/KeyStats.Dashboard.Tests
dotnet publish src/KeyStats.Agent -c Release   # NativeAOT
```

Règles du projet dans [CLAUDE.md](CLAUDE.md), méthode de contribution dans [CONTRIBUTING.md](CONTRIBUTING.md), historique dans [CHANGELOG.md](CHANGELOG.md).

### Agent sur une base de test

```powershell
dotnet publish src/KeyStats.Agent -c Release -o publish\agent
publish\agent\KeyStats.Agent.exe --db $env:TEMP\keystats-test.db
```

Sans `--db`, l'agent écrit dans `%LOCALAPPDATA%\KeyStats\keystats.db`. `--probe <secondes> [--db <chemin>]` capture pendant la durée donnée puis affiche des compteurs, sans aucun contenu.

### Commandes de l'agent

Un seul agent tourne par base et par session Windows : un second lancement s'arrête aussitôt. L'agent écoute un tube nommé `\\.\pipe\KeyStats.Agent.<session>.<clé>`, réservé à l'utilisateur courant et fermé aux connexions venues du réseau, où la clé dérive du chemin de la base. Chaque connexion porte une commande en ASCII suivie d'un saut de ligne, et reçoit une ligne en réponse (`ok`, `unknown` ou `failed`) :

| Commande | Effet |
| --- | --- |
| `snooze` | 5 minutes de pause de plus, comme un clic sur l'icône |
| `pause` | pause jusqu'à reprise manuelle |
| `resume` | fin de la pause par l'icône |
| `flush` | écrit tout ce qui est en attente avant de répondre ; `failed` si l'écriture échoue |
| `reload` | relit `settings.json` : applis exclues et dossier de sauvegarde appliqués tout de suite, seuils d'analyse au prochain démarrage ; `failed` si le fichier est refusé ou si l'agent ne peut pas les transmettre à la capture, les réglages en place sont alors gardés |
| `quit` | arrête l'agent, comme « Quitter KeyStats » |

Aucun texte ni titre de fenêtre ne passe par ce tube. La commande `snooze` du tube n'affiche pas de confirmation sur le compteur.

L'espace des tubes nommés est commun à la machine : un autre programme ou un autre compte peut prendre ce nom avant l'agent. L'agent tourne alors sans tube et retente toutes les 30 secondes ; `agent.log` reçoit `pipe-unavailable` avec le code d'erreur au premier échec, puis `pipe-open` et le nombre d'échecs quand le tube s'ouvre.

### Tableau de bord sur une base de test

```powershell
dotnet run --project src/KeyStats.Dashboard -- --db $env:TEMP\keystats-test.db
```

La fenêtre affiche une page WebView2 servie en mémoire sous `https://keystats.app/` : les fichiers de `wwwroot` et les routes `/api/…` passent par l'interception des requêtes, sans serveur ni port ouvert. Toute autre adresse est refusée. Le profil WebView2 est rangé dans `webview\`, à côté de la base. Le corps de la requête qui porte la phrase de secours est effacé après usage, mais les chaînes JavaScript et .NET restent en mémoire jusqu'au passage du ramasse-miettes : un vidage après plantage peut donc la contenir (voir « Vie privée »).

## Sécurité

Les vulnérabilités se signalent en privé par l'onglet Security du dépôt, selon [SECURITY.md](SECURITY.md), et jamais dans une issue publique.

## Licences

KeyStats est distribué sous licence MIT ([LICENSE](LICENSE)). Deux éléments tiers gardent leur propre licence, détaillés dans [NOTICE](NOTICE) :

- la table des longueurs de mots en français, dérivée de [Lexique 4.15](http://www.lexique.org) (New, Pallier, Schalchli, Bourgin et Gimenes, 2026), sous licence [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) ;
- Apache ECharts 6.1.0, sous licence Apache 2.0, dans `src/KeyStats.Dashboard/wwwroot/vendor/echarts/`.
