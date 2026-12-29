### Újdonságok ebben a verzióban

#### Javítva

- **Írásvédett szinkronfájlok:** ha nincs jogosultságod módosítani egy szinkronizált fájlt, a **Mentés** a **Beállítások ▸ Szinkronizálás** oldalon mostantól szürke, a mappa pedig csak olvasható. A beállításod visszatér, amint módosíthatod a fájlt. A csak olvasható fájlokat az alkalmazás többé nem cseréli le.
- **Mentés:** ha egy fájlt egy másik program tart nyitva, az alkalmazás már nem áll le. Újra próbálkozik, és ha a mentés továbbra sem sikerül, megőrzi a módosításaidat, jelzi ezt, és menti őket, amint a fájl szabad.
- **Kilépés:** az alkalmazás akkor is kilép, ha a szerkesztő már nem válaszol, és többé nem áll le egy fordítási nyelv telepítése közben.
- **Párbeszédablakok:** rövidebb gombfeliratok, amelyek teljesen kiférnek, és javított szövegek több nyelven.

#### Biztonság

- **A Quick Paste előnézete:** már nem futtatja a sablonokban lévő szkripteket, és semmit sem tölt be az internetről. A hivatkozások a böngészőben nyílnak meg.
- **Másoktól kapott fájlok:** egy `.ttmdata` fájl megnyitásakor az alkalmazás a csatolás előtt megkérdez. Biztonsági mentés visszaállításakor a szinkronizált mappákat csak `.ttmdata` fájlokba írja, és megkérdez, mielőtt olyan kiszolgálóhoz csatlakozna, amely még nincs a szinkronizálási beállításaidban.
- **Fordítási nyelvek:** az importált és letöltött nyelvek csak a saját mappájukba írhatnak.
