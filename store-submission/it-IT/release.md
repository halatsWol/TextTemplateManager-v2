### Novità di questa versione

#### Novità

- **Profili Incolla:** ogni modalità Incolla è ora un profilo Incolla, e possono essercene più di quelli integrati. **Impostazioni ▸ Profili Incolla** li elenca, e i modelli e Quick Paste scelgono un profilo come una modalità Incolla. I profili ufficiali per editor specifici arrivano con l'app o dal sito web; il controllo giornaliero di nuovi profili e dei loro aggiornamenti è disattivato finché non lo attivi lì.
- **HTML/Atlassian:** HTML/Jira ora si chiama HTML/Atlassian, il profilo ufficiale per gli editor Atlassian come Jira Cloud. I modelli impostati su HTML/Jira lo mantengono.
- **HTML/Xurrent:** un nuovo profilo ufficiale per l'editor di Xurrent, da scaricare in **Impostazioni ▸ Profili Incolla**: le righe vuote restano, i pannelli diventano tabelle con il loro simbolo.
- **Profili tuoi:** importa un file `.ttmprofile` di un collega, o semplicemente aprilo; esporta qualsiasi profilo per passarlo ad altri, oppure **duplica** uno ufficiale per modificarlo. **Esporta profilo iniziale** ti dà un punto di partenza per Solo testo, Markdown, HTML, RTF o un profilo composto da più formati. La pagina sui profili Incolla del sito web spiega come fare e come richiedere un profilo per un editor a cui nessuno si adatta ancora.
- **Formato del testo di Automatica:** **Impostazioni ▸ Generale ▸ Automatica: formato del testo** sceglie se Automatica mette testo semplice o Markdown accanto a HTML e RTF.
- **Profili mancanti:** un modello il cui profilo non è installato su questo PC, ad esempio da un file sincronizzato, viene incollato con il suo profilo di riserva (Solo testo, Markdown, RTF o HTML) e mostra un avviso. Le versioni precedenti di TextTemplateManager lo incollano nella sua vecchia modalità Incolla.
- **Estensione del browser:** TTM-Connect 1.3 elenca i profili Incolla e incolla con essi. Le versioni precedenti dell'estensione continuano a funzionare con le modalità Incolla.
- **App predefinita:** **Impostazioni ▸ Integrazioni ▸ Imposta come predefinita…** apre le app predefinite di Windows su TextTemplateManager, per sceglierla di nuovo per i file `.ttmdata` e `.ttmprofile`.

#### Miglioramenti

- **Editor:** i menu Formato, Pannello e allineamento segnano dove si trova il cursore, e il pulsante Formato ora mostra H₁.
- **Windows App SDK 2.7:** TextTemplateManager ora funziona con il Windows App SDK più recente.

#### Correzioni

- **Elenchi Markdown:** i paragrafi successivi di una voce non si uniscono più al primo, e le sottovoci sotto i passaggi numerati sono allineate al testo del passaggio.
- **Elenchi RTF:** il testo di una voce ora sta sulla riga del suo punto elenco invece che sotto, ad esempio in Word e Outlook.
