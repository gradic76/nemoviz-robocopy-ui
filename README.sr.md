# Nemoviz Robocopy UI

[English](README.md) · [Hrvatski](README.hr.md) · **Srpski**

Nemoviz Robocopy UI je grafički interfejs za Windowsov konzolni program **Robocopy**. Napravljen je da pojednostavi kopiranje, bez pisanja komandi ili batch datoteka punih putanja, argumenata i prekidača. Jednako je koristan i slepima i svekolikoj svetskoj populaciji.

Izaberete izvor i odredište, način kopiranja i nekoliko opcija, a program složi komandu, pokrene je i na kraju običnim rečima javi šta se dogodilo.

## Pristupačnost

Program je napravljen za rad sa čitačem ekrana (JAWS, NVDA) i sve se radi tastaturom. Prozor je običan Windowsov dijalog: svaka kontrola ima ime, a prečice se izgovaraju kroz podvučena slova.

## Preuzimanje

**[Preuzmite Nemoviz Robocopy UI (zip)](https://github.com/gradic76/nemoviz-robocopy-ui/releases/latest/download/Nemoviz-Robocopy-UI.zip)**

Veza uvek vodi na najnoviju verziju. Starije verzije su na stranici [Releases](https://github.com/gradic76/nemoviz-robocopy-ui/releases).

Program je jedna datoteka i ne instalira se: raspakujte zip bilo gde i pokrenite `Nemoviz Robocopy UI.exe`. Podešavanja ne pamti, pa za uklanjanje izbrišite tu datoteku.

Potrebno je:

- Windows 10 ili 11, 64-bitni;
- .NET Framework 4.8, koji Windows 10 i 11 već imaju.

Program nije digitalno potpisan, pa Windows SmartScreen pri prvom pokretanju može da javi nepoznatog izdavača. Tada izaberite Više informacija, pa Ipak pokreni.

## Kako se koristi

- **A, izvor** (Alt+A): fascikla iz koje se kopira. **Izaberi izvor** (Alt+Z) otvara Windowsov izbor fascikle.
- **B, odredište** (Alt+B): fascikla u koju se kopira; ako ne postoji, biće napravljena. **Izaberi odredište** (Alt+D).
- **Način**: kopiranje sa potfasciklama, samo glavne fascikle, preslikavanje (odredište postaje tačna kopija izvora i višak se briše) ili premeštanje.
- **Šta kopirati**: sadržaj sa atributima i vremenima, uz to dozvole, ili još i vlasnika (to traži administratora).
- **Broj ponavljanja**, **Pauza** i **Broj niti**: ponašanje kod zaključanih datoteka i brzina.
- **Simulacija**: ništa ne kopira niti briše, samo pokaže šta bi se dogodilo. Dobro je pre preslikavanja.
- Ostala polja za potvrdu: nastavljanje velikih datoteka, preskakanje novijih datoteka na odredištu i veza ka drugim fasciklama, izostavljanje skrivenih i sistemskih datoteka, čuvanje evidencije u Dokumenti\Robocopy.
- **Izostavi fascikle** i **Izostavi datoteke**: imena, putanje ili džoker znakovi, odvojeni tačkom i zarezom.
- **Komanda**: komanda koja će biti pokrenuta, radi provere i kopiranja.

Tasteri na dnu:

- **Potvrdi** (Alt+P) pokreće kopiranje. Preslikavanje i premeštanje pre toga traže potvrdu.
- **Zaustavi** (Alt+U) prekida kopiranje koje je u toku.
- **Pomoć** (Alt+M) otvara meni: Pomoć (F1), Proveri ažuriranja, Šta je novo, O programu.
- **Izlaz** (Alt+I) zatvara program. Esc ne zatvara prozor, da se ne bi zatvorio slučajno.

Napredak kopiranja vidi se u naslovu prozora, a na kraju stiže rezime sa brojem kopiranih, preskočenih i neuspelih datoteka i ponudom da se otvori evidencija.

## Jezici

Interfejs je na hrvatskom, engleskom i srpskom, latinicom i ćirilicom. Jezik se bira sam, prema jeziku Windowsa; za ostale jezike program je na engleskom.

## Izgradnja iz izvornog koda

C# na .NET Frameworku 4.8, bez dodatnih biblioteka. `bash gradi.sh` gradi program prevodiocem csc iz Visual Studija; putanja je upisana na početku skripte.

## Licenca i autori

Slobodan softver pod licencom GNU General Public License, verzija 3 ([LICENSE](LICENSE)).

Dizajn i projekat: Nemoguća vizija · Kodiranje: Claude (Anthropic) · [nemoviz.org](https://nemoviz.org)
