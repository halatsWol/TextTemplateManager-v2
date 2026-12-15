### Nouveautés de cette version

#### Nouveau

- **Profils de collage :** chaque mode de collage est désormais un profil de collage, et il peut y en avoir plus que ceux intégrés. **Paramètres ▸ Profils de collage** les liste, et les modèles et Quick Paste choisissent un profil comme un mode de collage. Les profils officiels pour des éditeurs particuliers sont fournis avec l'application ou viennent du site web ; la vérification quotidienne des nouveaux profils et de leurs mises à jour reste désactivée tant que vous ne l'activez pas à cet endroit.
- **HTML/Atlassian :** HTML/Jira s'appelle désormais HTML/Atlassian, le profil officiel pour les éditeurs Atlassian comme Jira Cloud. Les modèles réglés sur HTML/Jira le conservent.
- **HTML/Xurrent :** un nouveau profil officiel pour l'éditeur de Xurrent, à télécharger dans **Paramètres ▸ Profils de collage** : les lignes vides sont conservées, les panneaux deviennent des tableaux avec leur symbole.
- **Vos propres profils :** importez un fichier `.ttmprofile` d'un collègue, ou ouvrez-le simplement ; exportez n'importe quel profil pour le transmettre, ou **dupliquez** un profil officiel pour le modifier. **Exporter le profil de départ** vous donne un point de départ pour Texte brut, Markdown, HTML, RTF ou un profil composé de plusieurs formats. La page sur les profils de collage du site web explique comment faire, et comment demander un profil pour un éditeur auquel aucun ne convient encore.
- **Format du texte d'Automatique :** **Paramètres ▸ Général ▸ Automatique : format du texte** choisit si Automatique place du texte brut ou du Markdown à côté du HTML et du RTF.
- **Profils manquants :** un modèle dont le profil n'est pas installé sur ce PC, par exemple venant d'un fichier synchronisé, est collé avec son profil de secours (Texte brut, Markdown, RTF ou HTML) et affiche un badge. Les versions antérieures de TextTemplateManager le collent dans son ancien mode de collage.
- **Extension de navigateur :** TTM-Connect 1.3 liste les profils de collage et colle avec eux. Les versions antérieures de l'extension continuent de fonctionner avec les modes de collage.
- **Application par défaut :** **Paramètres ▸ Intégrations ▸ Définir par défaut…** ouvre les applications par défaut de Windows sur TextTemplateManager, pour la choisir à nouveau pour les fichiers `.ttmdata` et `.ttmprofile`.

#### Amélioré

- **Éditeur :** les menus Format, Panneau et alignement indiquent où se trouve le curseur, et le bouton Format affiche désormais H₁.
- **Windows App SDK 2.7 :** TextTemplateManager fonctionne désormais avec le Windows App SDK le plus récent.

#### Corrigé

- **Listes Markdown :** les paragraphes suivants d'un élément de liste ne se fondent plus dans le premier, et les sous-éléments sous des étapes numérotées s'alignent sur le texte de l'étape.
- **Listes RTF :** le texte d'un élément se trouve désormais sur la ligne de sa puce et non en dessous, par exemple dans Word et Outlook.
