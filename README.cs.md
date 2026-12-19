# SC Contract Tracker

[English](README.md) · **Čeština**

[![Podpoř vývoj na Ko-fi](https://img.shields.io/badge/Podpo%C5%99%20v%C3%BDvoj%20na%20Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white)](https://ko-fi.com/snikercze)

**Aplikace je a zůstane zdarma.** Pokud ti pomáhá, můžeš její vývoj dobrovolně podpořit – nic se tím neodemyká.

Desktopová aplikace pro Windows, která ve hře **Star Citizen** sleduje tvoje přijaté kontrakty,
měří, jak dlouho ti trvají, a počítá **výdělek v aUEC za hodinu**.

> Neoficiální a nezávislý fanouškovský nástroj. Není spojený s Roberts Space Industries (RSI)
> ani Cloud Imperium Games (CIG) a není jimi podporovaný.
> Aplikace nic nemění ve hře, nečte její paměť a nic do hry neposílá.

## Co umí

- **Automaticky zachytí kontrakty** – přijetí, dokončení, selhání, opuštění i ukončení při odhlášení, s přesným časem.
- **Přehled aktivních kontraktů** – kompaktní karty s typem kontraktu, zadavatelem, odměnou, časem přijetí
  a **aktuálním úkolem** (co a kde udělat). Po splnění úkolu se hned ukáže další. Kartu jde rozbalit na všechny detaily.
  Ukončený kontrakt zůstává v přehledu označený výsledkem, dokud nestiskneš **Vyčistit** nebo aplikaci nezavřeš
  (v historii je hned).
- **Odměna, zadavatel, popis a úkoly** se načtou z mobiGlasu, když otevřeš *Contracts › Accepted*.
- **Poplatek za přijetí** a **čistý výdělek** (odměna − poplatek).
- **3 nejbližší místa** ke každému kontraktu a co tam udělat.
- **Historie** – barevně podle výsledku, seskupení podle typu / zadavatele / názvu, rozbalení na celou kartu,
  úpravy, mazání, filtr období.
- **Statistiky** – počet kontraktů, úspěšnost, výdělek, průměr a medián odměny, doby, **aUEC/h** a nejlepší kontrakty,
  celkem i po skupinách.
- **Blueprinty a předměty** – přehled všeho, co jsi za kontrakty získal, s hledáním.
- **Ruční zadání a úprava** kontraktu, včetně všech údajů.
- **Režim dokončení AUTO / MANU** – kontrakt se ukončí sám podle hry, nebo až tlačítkem v aplikaci.
- **Import starší historie** z předchozích herních sezení.
- **Tabulky podle sebe** – zobrazení/skrytí sloupců, šířka a pořadí (pravé tlačítko na hlavičce).
- **Telemetrie hry (volitelné)** – živý cíl, postup a časový limit kontraktu, který máš ve hře sledovaný,
  skutečná výplata podle zůstatku a přesná poloha. Ve výchozím stavu vypnuto.
- **Automatické aktualizace** – nová verze se stáhne sama.

## Instalace

1. Stáhni **`ScContractTracker-win-Setup.exe`** z [Releases](../../releases) a spusť ho.
   Instalace nepotřebuje práva administrátora.
   Zástupce se vytvoří v nabídce Start; při prvním spuštění se aplikace zeptá, jestli chceš zástupce i na ploše.
2. Při prvním spuštění zkontroluj v *Nastavení › Předvolby* cestu ke hře
   (výchozí `C:\Program Files\Roberts Space Industries\StarCitizen\LIVE`) a jazyk hry.
3. Hraj. Aplikaci můžeš mít otevřenou vedle hry nebo na druhém monitoru.

**Požadavky:** Windows 10 (verze 2004 a novější) nebo Windows 11.

## Tipy pro používání

- **Odměna a popis kontraktu:** po přijetí kontraktu otevři v mobiGlasu *Contracts › Accepted* a klikni na kontrakt.
  Aplikace si údaje přečte sama. Ručně to spustíš přes *Nápověda › Přečíst mobiGlas*.
- **Režim zobrazení hry:** funguje okno, Borderless i Fullscreen. Kdyby aplikace ve stavovém řádku hlásila černý obraz,
  stiskni ve hře na záložce Accepted **PrtScn** – aplikace si snímek obrazovky přečte.
- **Rozpoznávání textu:** aplikace používá rozpoznávání textu z Windows. Pokud chybí pro jazyk hry, aplikace ho
  doinstaluje sama (Windows se jednou zeptá na potvrzení). Později ho spustíš z *Nastavení › Nainstalovat OCR pro jazyk hry*.
- **Poloha pro nejbližší místa:** napiš do chatu ve hře `/showlocation` – aplikace souřadnice převezme ze schránky.
- **Starší kontrakty:** *Soubor › Import historie z logbackups…* načte kontrakty, blueprinty a předměty z předchozích sezení.
- **Pád hry:** přijaté kontrakty zůstávají aktivní (stejně jako ve hře). Odhlášení nebo ukončení hry přes menu je ukončí.
- **Když aplikace čte špatné hodnoty:** *Nápověda › Uložit diagnostiku OCR* a pošli uložené soubory v [Issues](../../issues).

## Telemetrie hry (volitelné)

Star Citizen má oficiální lokální telemetrickou službu. Když ji zapneš, aplikace dostane přesnější údaje
i bez čtení mobiGlasu. **Ve výchozím stavu je vypnutá** – dokud ji nezapneš, aplikace se nikam nepřipojuje.

1. Ve hře je telemetrie ve výchozím stavu vypnutá. Do souboru `user.cfg` ve složce hry si sám přidej řádek
   (aplikace soubory hry nikdy nemění) a restartuj hru:

   ```
   server.game.telemetry.enabled = 1
   ```
2. Ve hře si zkopíruj passphrase z *Options › Comms, FOIP, VR & Head Tracking*.
3. V aplikaci otevři *Nastavení › Předvolby › Telemetrie hry*, zaškrtni přepínač, vlož passphrase a stiskni
   **Test spojení**. Adresa a port (`127.0.0.1:2942`) obvykle zůstávají beze změny.

Malý indikátor ve stavovém řádku ukazuje stav: *Odpojeno / Připojuji / Připojeno / Špatná passphrase*.
Když hra passphrase odmítne (třeba po vygenerování nové ve hře), vlož do nastavení tu novou.

Co tím získáš:

- **Sledovaný kontrakt** – název, zadavatel, aktuální cíl, postup (N/M) a časový limit kontraktu, který máš
  ve hře sledovaný. Telemetrie hlásí jen sledovaný kontrakt; ostatní fungují jako dosud.
- **Skutečná výplata** – přírůstek zůstatku aUEC do minuty od dokončení kontraktu, ve vlastním sloupci v Historii
  a Statistikách (skryješ ho pravým tlačítkem na hlavičce tabulky). Odměna přečtená z mobiGlasu zůstává beze změny.
  Když během jedné minuty skončí víc kontraktů, výplata se označí jako nejistá.
- **Poloha** – aktuální místo pro *3 nejbližší místa*, bez psaní `/showlocation`.
- **Kvantový skok** – cíl, zbývající čas a vzdálenost na kartě sledovaného kontraktu.

Popis, nabízená odměna a poplatek za přijetí se dál čtou z mobiGlasu.

## Jazyky

V *Nastavení* nastavíš zvlášť **jazyk aplikace** a **jazyk hry** (podle jazyka, ve kterém hraješ).
Vestavěná je angličtina, čeština a němčina.

## Data a soukromí

Vše zůstává jen na tvém počítači ve složce `%AppData%\ScContractTracker` (historie, nastavení).
Aplikace nic neodesílá; připojuje se jen ke GitHubu kvůli kontrole nových verzí (lze vypnout v nastavení).

Se zapnutou telemetrií hry se aplikace navíc připojuje k telemetrické službě hry **na tvém vlastním počítači**
a čte: sledovaný kontrakt (název, zadavatel, aktuální cíl, postup, časový limit), zůstatek aUEC, polohu,
cíl kvantového skoku a stav hry (menu / načítání / ve hře). Data jen čte – nikdy ve hře nespouští žádnou akci
a nic z nich neodesílá mimo tvůj počítač. Jméno hráče se neukládá ani nezobrazuje.
Passphrase se ukládá zašifrovaná pro tvůj účet Windows.

## Podpora

Aplikace je a zůstane zdarma. Pokud ti pomáhá, můžeš její vývoj dobrovolně podpořit na [Ko-fi](https://ko-fi.com/snikercze) – nic se tím neodemyká.

## Chyby a nápady

Nahlas je v sekci [Issues](../../issues).

## Licence

MIT © 2026 Jiří Libich.
Star Citizen® je ochranná známka Cloud Imperium Rights LLC. Tento projekt je neoficiální a nezávislý; není spojený
s Roberts Space Industries ani Cloud Imperium Games a není jimi podporovaný.

Definice telemetrického rozhraní ve složce `src/ScContractTracker.Telemetry/Protos` pocházejí z
[cig-oss/sc-stardeck-plugin](https://github.com/cig-oss/sc-stardeck-plugin) a vztahují se na ně
Star Citizen Developer Terms, ne licence MIT tohoto projektu.
