# Nemoviz Robocopy UI

[English](README.md) · **Hrvatski** · [Srpski](README.sr.md)

Nemoviz Robocopy UI je grafičko sučelje za Windowsov konzolni program **Robocopy**. Napravljen je da pojednostavi kopiranje, bez pisanja naredbi ili batch datoteka punih putanja, argumenata i preklopnika. Jednako je koristan i slijepima i svekolikoj svjetskoj populaciji.

Odaberete izvor i odredište, način kopiranja i nekoliko mogućnosti, a program složi naredbu, pokrene je i na kraju običnim riječima javi što se dogodilo.

## Pristupačnost

Program je napravljen za rad s čitačem ekrana (JAWS, NVDA) i sve se radi tipkovnicom. Prozor je običan Windowsov dijalog: svaka kontrola ima ime, a prečaci se izgovaraju kroz podcrtana slova.

## Preuzimanje

**[Preuzmite Nemoviz Robocopy UI (zip)](https://github.com/gradic76/nemoviz-robocopy-ui/releases/latest/download/Nemoviz-Robocopy-UI.zip)**

Poveznica uvijek vodi na najnoviju inačicu. Starije inačice su na stranici [Releases](https://github.com/gradic76/nemoviz-robocopy-ui/releases).

Program je jedna datoteka i ne instalira se: raspakirajte zip bilo kamo i pokrenite `Nemoviz Robocopy UI.exe`. Postavke ne pamti, pa za uklanjanje obrišite tu datoteku.

Treba:

- Windows 10 ili 11, 64-bitni;
- .NET Framework 4.8, koji Windows 10 i 11 već imaju.

Program nije digitalno potpisan, pa Windows SmartScreen pri prvom pokretanju može javiti nepoznatog izdavača. Tada odaberite Više informacija, pa Ipak pokreni.

## Kako se koristi

- **A, izvor** (Alt+A): mapa iz koje se kopira. **Odaberi izvor** (Alt+Z) otvara Windowsov izbor mape.
- **B, odredište** (Alt+B): mapa u koju se kopira; ako ne postoji, bit će stvorena. **Odaberi odredište** (Alt+D).
- **Način**: kopiranje s podmapama, samo glavne mape, zrcaljenje (odredište postaje točna kopija izvora i višak se briše) ili premještanje.
- **Što kopirati**: sadržaj s atributima i vremenima, uz to dozvole, ili još i vlasnika (to traži administratora).
- **Broj ponavljanja**, **Pauza** i **Broj niti**: ponašanje kod zaključanih datoteka i brzina.
- **Simulacija**: ništa ne kopira ni briše, samo pokaže što bi se dogodilo. Dobro je prije zrcaljenja.
- Ostale kvačice: nastavljanje velikih datoteka, preskakanje novijih datoteka na odredištu i poveznica na druge mape, izostavljanje skrivenih i sistemskih datoteka, spremanje zapisnika u Dokumenti\Robocopy.
- **Izostavi mape** i **Izostavi datoteke**: imena, putanje ili zamjenski znakovi, odvojeni točkom-zarezom.
- **Naredba**: naredba koja će se pokrenuti, za provjeru i kopiranje.

Tipke na dnu:

- **Potvrdi** (Alt+P) pokreće kopiranje. Zrcaljenje i premještanje prije toga traže potvrdu.
- **Zaustavi** (Alt+U) prekida kopiranje koje je u tijeku.
- **Pomoć** (Alt+M) otvara izbornik: Pomoć (F1), Provjeri ažuriranja, Što je novo, O programu.
- **Izlaz** (Alt+I) zatvara program. Esc ne zatvara prozor, da se ne bi zatvorio slučajno.

Napredak kopiranja vidi se u naslovu prozora, a na kraju dolazi sažetak s brojem kopiranih, preskočenih i neuspjelih datoteka i ponudom da se otvori zapisnik.

## Jezici

Sučelje je na hrvatskom, engleskom i srpskom, latinicom i ćirilicom. Jezik se bira sam, prema jeziku Windowsa; za ostale jezike program je na engleskom.

## Izgradnja iz izvornog koda

C# na .NET Frameworku 4.8, bez dodatnih biblioteka. `bash gradi.sh` gradi program prevoditeljem csc iz Visual Studia; putanja je upisana na početku skripte.

## Licenca i autori

Slobodni softver pod licencom GNU General Public License, inačica 3 ([LICENSE](LICENSE)).

Dizajn i projekt: Nemoguća vizija · Kodiranje: Claude (Anthropic) · [nemoviz.org](https://nemoviz.org)
