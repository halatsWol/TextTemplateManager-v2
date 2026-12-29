### Nouveautés de cette version

#### Corrigé

- **Fichiers de synchronisation protégés en écriture :** si vous n'avez pas l'autorisation de modifier un fichier synchronisé, **Enregistrer** est désormais grisé dans **Paramètres ▸ Synchronisation** et le dossier est en lecture seule. Votre réglage revient dès que vous pouvez modifier le fichier. Un fichier que vous pouvez seulement lire n'est plus remplacé.
- **Enregistrement :** un fichier ouvert dans un autre programme ne provoque plus la fermeture de l'application. Elle réessaie et, si l'enregistrement échoue encore, elle conserve vos modifications, vous en informe et les enregistre dès que le fichier est libre.
- **Fermeture :** l'application se ferme aussi lorsque l'éditeur ne répond plus, et ne s'arrête plus au milieu de l'installation d'une langue de traduction.
- **Boîtes de dialogue :** des boutons plus courts, dont le texte s'affiche en entier, et des formulations corrigées dans plusieurs langues.

#### Sécurité

- **Aperçu de Quick Paste :** il n'exécute plus les scripts d'un modèle et ne charge rien depuis Internet. Les liens s'ouvrent dans votre navigateur.
- **Fichiers d'autres personnes :** à l'ouverture d'un fichier `.ttmdata`, l'application demande avant de le lier. La restauration d'une sauvegarde n'écrit les dossiers synchronisés que dans des fichiers `.ttmdata` et demande avant de se connecter à un serveur absent de vos paramètres de synchronisation.
- **Langues de traduction :** les langues importées et téléchargées ne peuvent plus écrire que dans leur propre dossier.
