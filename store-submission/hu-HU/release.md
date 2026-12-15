### Újdonságok ebben a verzióban

#### Új

- **Beillesztési profilok:** minden beillesztési mód most beillesztési profil, és a beépítetteken kívül több is lehet. A **Beállítások ▸ Beillesztési profilok** sorolja fel őket, a sablonok és a Quick Paste pedig ugyanúgy választanak profilt, mint beillesztési módot. Az egyes szerkesztőkhöz készült hivatalos profilok az alkalmazással vagy a webhelyről érkeznek; az új profilok és frissítéseik napi ellenőrzése ki van kapcsolva, amíg ott be nem kapcsolod.
- **HTML/Atlassian:** a HTML/Jira neve mostantól HTML/Atlassian, ez a hivatalos profil az Atlassian-szerkesztőkhöz, például a Jira Cloudhoz. A HTML/Jira beállítású sablonok megtartják.
- **HTML/Xurrent:** új hivatalos profil a Xurrent szerkesztőjéhez, letölthető a **Beállítások ▸ Beillesztési profilok** oldalon: az üres sorok megmaradnak, a panelekből a szimbólumukkal ellátott táblázatok lesznek.
- **Saját profilok:** importálj egy kollégától kapott `.ttmprofile` fájlt, vagy egyszerűen nyisd meg; exportálj bármely profilt, hogy továbbadd, vagy **duplikálj** egy hivatalosat, hogy módosítsd. A **Kezdőprofil exportálása** kiindulópontot ad Csak szöveg, Markdown, HTML, RTF vagy több formátumból összetett profilhoz. A webhely beillesztési profilokról szóló oldala elmagyarázza, hogyan, és azt is, hogyan kérhetsz profilt egy olyan szerkesztőhöz, amelyhez még egyik sem illik.
- **Automatikus szövegformátum:** a **Beállítások ▸ Általános ▸ Automatikus: szövegformátum** dönti el, hogy az Automatikus mód a HTML és az RTF mellé egyszerű szöveget vagy Markdownt tesz.
- **Hiányzó profilok:** az a sablon, amelynek profilja nincs telepítve ezen a gépen, például egy szinkronizált fájlból, a tartalékprofiljával (Csak szöveg, Markdown, RTF vagy HTML) illesztődik be, és jelzést mutat. A TextTemplateManager régebbi verziói a korábbi beillesztési módjában illesztik be.
- **Böngészőbővítmény:** a TTM-Connect 1.3 felsorolja a beillesztési profilokat, és azokkal illeszt be. A bővítmény régebbi verziói továbbra is a beillesztési módokkal működnek.
- **Alapértelmezett alkalmazás:** a **Beállítások ▸ Integrációk ▸ Beállítás alapértelmezettként…** a Windows Alapértelmezett alkalmazások oldalát a TextTemplateManagernél nyitja meg, hogy újra kiválaszd a `.ttmdata` és `.ttmprofile` fájlokhoz.

#### Továbbfejlesztve

- **Szerkesztő:** a Formátum, a Panel és az igazítás menüje jelöli, miben áll a kurzor, a Formátum gomb pedig most H₁-et mutat.
- **Windows App SDK 2.7:** a TextTemplateManager most a legújabb Windows App SDK-n fut.

#### Javítva

- **Markdown-listák:** egy listaelem további bekezdései már nem folynak bele az elsőbe, a számozott lépések alatti alelemek pedig a lépés szövegéhez igazodnak.
- **RTF-listák:** egy elem szövege most a felsorolásjel sorában áll, nem alatta, például a Wordben és az Outlookban.
