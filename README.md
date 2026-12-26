# Pokloni 1.9.2

Windows aplikacija za [Prolećeš kroz praznike?](https://www.redbull.com/rs-sr/cartoons/proleces-kroz-praznike#igraj). Prepoznaje poklone na ekranu i upravlja mišem u jednom ili dva taba igre.

**[Preuzmi Pokloni.exe za Windows](https://github.com/mihajloss/redbull/releases/latest/download/Pokloni.exe)** i pokreni ga iz foldera u koji možeš da upisuješ fajlove. Za proveru bez pomeranja miša koristi **F7**. Pritisni **Esc** za prekid igre.

## F10 za dva taba u Chrome-u

1. Zatvori staru verziju i pokreni **Pokloni.exe**. Proveri da u naslovu piše **Pokloni 1.9.2**. U polje **Početni prag za F10** upiši željeni broj poena. Početna vrednost je **100.000**. Unosi `85000`, `85.000` i `85,000` su jednaki. Aplikacija čuva prag u fajlu `prag-f10.txt` pored programa.
2. U istom Chrome prozoru otvori dva taba „Prolećeš kroz praznike?“. Namesti isti zum i položaj igre u oba taba. Ako želiš da sačuvaš postojeći rezultat, počni od taba koji ga prikazuje. Drugi tab ostavi na uputstvu sa dugmadima „Nazad“ i „Dalje“ ili na prikazu rezultata.
3. Aktiviraj Chrome i postavi miš na plavi red „Ti“, na sredinu uputstva ili na tablu tokom odbrojavanja. Pritisni **F10**. Proveri da u aplikaciji piše **F10 • TAB** uz broj taba i cilj. F10 možeš da uključiš i tokom runde pokrenute pomoću F8 ili F9.
4. Ostavi Chrome u prvom planu i prepusti miš botu. Pritisni **Esc** za prekid. Pri ponovnom uključivanju F10 započinje novo poređenje od trenutno otvorenog taba, sa pragom iz polja.

Za prvi prelazak dovoljno je dostići podešeni prag. Bot menja tab kad se završi runda i pojavi rezultat. Proverava i rezultat koji je već prikazan u redu „Ti“. Ako je prag 130.000 i u aktivnom tabu piše 134.176, ostavlja taj rezultat otvoren i prelazi u drugi tab. Tamo ponavlja runde dok ne osvoji bar 134.177. Pri izjednačenju igra ponovo u istom tabu. Nema ograničenja broja promena.

Bot koristi Windows UI Automation da prepozna dva taba po naslovu i pročita poene iz plavog reda. Ako Chrome ne prikaže tekst tog reda, bot može da koristi stabilno očitane poene sa kraja upravo odigrane runde. Broj cifara mora da se poklopi sa slikom plavog reda. Bot ne pritiska „Prijavi rezultat“.

Kad su u prozoru samo dva taba igre, bot bira odredište preko **Ctrl+1** ili **Ctrl+2**. Ako ima još tabova, bira tab igre preko Windows UI Automation. Dok piše „Čekam da Chrome aktivira tab“, bot čeka potvrdu promene. Ako je prethodni tab i dalje aktivan, pokušaće još najviše dva puta. Pri poslednjem pokušaju može nakratko da pomeri miš do drugog taba, klikne na njegovu sredinu i vrati miš na igru. Ako Chrome u roku od šest sekundi ne potvrdi promenu, bot staje i ostavlja rezultat otvoren.

## F9 za ponavljanje do 100.000 poena

1. Pokreni **Pokloni.exe** i otvori igru u pregledaču. Neka prozor igre bude aktivan i cela tabla vidljiva.
2. Postavi miš na plavi red „Ti“ na ekranu sa rezultatom ili na sredinu table tokom odbrojavanja. Pritisni **F9**. Ako bot već igra jednu rundu pomoću F8, možeš da uključiš F9 u toku te runde.
3. Ostavi pregledač u prvom planu i prepusti miša botu. Za prekid pritisni **Esc**.

Posle runde bot bira „Dalje“ i proverava rezultat u plavom redu „Ti“. Ako je rezultat manji od 100.000, bira „Igraj opet“ i čeka novu tablu. Cilj važi za **jednu rundu**. Čim dostigneš najmanje 100.000, bot staje i ostavlja rezultat na ekranu. Ne pritiska „Prijavi rezultat“.

U režimu F9 bot broji cifre prema širini broja u tabeli i proverava da svako mesto sadrži cifru. Šest ili više cifara znači da je cilj dostignut. Ako ne može da potvrdi ekran ili rezultat u roku od 16 sekundi, zaustavlja se. Promena aktivnog prozora i pomeranje miša izvan table takođe prekidaju rad.

| Taster | Radnja |
| --- | --- |
| F7 | Prikaži boje i predloženi potez bez upravljanja mišem |
| F8 | Odigraj jednu rundu |
| F9 | Ponavljaj do najmanje 100.000 poena |
| F10 | Igraj naizmenično u dva taba dok svaki sledeći rezultat ne premaši prethodni |
| Esc | Zaustavi |

Pre korišćenja u takmičenju proveri da li pravila dozvoljavaju automatizaciju.

## Ako nešto ne radi

Od verzije 1.8 program pri pokretanju otvara **pokloni.log** pored `Pokloni.exe` i dopisuje događaje sa lokalnim vremenom. Ako bot stane, potraži poslednji zapis **STOP** ili **GREŠKA** i nekoliko redova iznad njega. Kod greške se beleže tip, šifra i trag poziva čak i kad poruka nedostaje. Ako program ne može da upiše razlog zaustavljanja, prikazuje upozorenje u prozoru.

Za F10 se beleže runda, faza, tab, cilj, poeni sa table, izvor očitanog rezultata, odluka o ponavljanju i pokušaji promene taba. Vrednost `-1` znači da poeni nisu potvrđeni. Fajl možeš da čitaš i dok program radi.

Ako Chrome tokom provere rezultata zameni tekst stranice i vrati grešku `0x80040201`, verzija 1.9 ponovo čita rezultat. Pre nastavka traži tri stabilna očitavanja. Ako ne uspe da potvrdi rezultat u postojećem roku od 16 sekundi, bot se zaustavlja i ostavlja rezultat otvoren.

- Ako se čuje zvučni signal, proveri da li je pregledač aktivan i da li je kursor unutar table. Zatvori prozore koji je prekrivaju. Ako je tabla isečena, smanji zum pregledača i ponovo pritisni **F7**.
- Ako piše **F9 • CILJ DOSTIGNUT**, uključen je režim za jedan tab. Ostavi rezultat otvoren, postavi miš na red „Ti“ dok je Chrome aktivan i pritisni **F10**.
- Na nekim tastaturama moraš da držiš **Fn** uz funkcijske tastere. Ako je taster zauzet, zatvori drugu kopiju programa. Pokloni ponovo pokušava da preuzme slobodne tastere.
- Ako se boje poklapaju, a pokloni promašuju, prekini sa **Esc**. Za proveru nišanjenja koristan je kratak snimak cele table sa vidljivim kursorom i nekoliko bacanja. Dužina i ugao poteza podešavaju se u konstruktoru `Move` u `src/Strategy.cs`.

## Kako bira poteze

Pri pokretanju i između rundi aplikacija traži tablu na monitoru na kojem igraš. Tokom runde čita samo oblast table. Obrada slike je lokalna. Program ne čuva snimke ekrana.

1. Limenka ima prednost. Ako više dimnjaka traži istu boju, prednost ima dimnjak sa samo jednom upaljenom lampicom te boje. Ako poklon već leti ka njoj, sledeći poklon te boje može da ode drugom dimnjaku. Za ostale poteze bot prvo bira dimnjake kojima nedostaje manje poklona.
2. Bot proverava redosled do četiri vidljiva poteza unapred. Kod jednakog prioriteta pokušava da završi više dimnjaka i iskoristi poklone pre nego što odu sa trake. Izvršava prvi potez i na sledećem snimku ponovo računa plan. Broj planiranih poteza vidi se u režimu **F7**.
3. Za srednji dimnjak bot može da baci poklon već sa početka trake čim potvrdi njegovu boju. Povlači ga nagore i malo udesno. Što je poklon bliže sredini, to je pomeranje udesno manje. Iz srednje zone povlači ga pravo nagore. Kada poklon prođe tu zonu, može da ga pošalje u bočni dimnjak. Ugao ranog bacanja podešava se preko `centerPull` u `src/Strategy.cs`.
4. Bot proverava obe ivice trake ispod kutija. Tokom crvenog ili zelenog bljeska prikazuje poklone pogođene odsjajem sivom bojom i čeka da ponovo vidi njihovu boju. Limenke i poklone izvan odsjaja i dalje može da uzme. Nova boja lampice mora biti stabilna najmanje 50 ms, a za poklon je potrebno najmanje 30 ms jasnog očitavanja. Bot ponovo proverava celu traku pri promeni lampica.
5. Povlačenje miša traje oko 75 ms, uz pauzu od najmanje 50 ms. Posle klika na limenku pauza je 100 ms. Stvarna brzina zavisi od računara i igre.
6. Ako isti predmet ostane na traci i nastavi da se kreće najmanje 180 ms posle puštanja miša, bot može još jednom da pokuša da ga uzme. Pre drugog pokušaja ponovo proverava boju i cilj.

## Statistika rundi

Po završetku runde u režimu **F8**, **F9** ili **F10**, aplikacija dodaje red u **statistika.csv** pored programa. Pregled pomoću **F7**, prekid tasterom **Esc** i otvaranje već gotovog rezultata ne dodaju rundu. Rekord i prosek ostaju sačuvani između pokretanja. Ako je CSV zaključan, zatvori ga u drugom programu pre sledeće runde.

Bot očitava broj poena na vrhu table. Porast ili pad poena oko sekundu nakon bacanja koristi za procenu pogodaka i grešaka. Ako igra spoji više promena ili vreme istekne dok je poklon u letu, deo bacanja može ostati nepotvrđen. Neuspela hvatanja se beleže posebno. Limenka se računa kada posle klika nestane sa trake pre izlazne ivice. Nečitljiv završni rezultat ostaje prazan i ne ulazi u prosek.

## Izgradnja iz izvornog koda i testovi

Zatvori aplikaciju i otvori PowerShell u korenu repozitorijuma. Skripta koristi .NET Framework i sistemski C# kompajler. Za izgradnju samo aplikacije pokreni `.\src\build.cmd`. Sledeće komande prave i testni program i proveravaju upis loga bez snimka.

```powershell
.\src\build.cmd test
.\src\Replay.exe --check-log
```

Za naredne provere potrebni su FFmpeg u putanji `PATH` i tačno određeni referentni snimci. Snimci nisu deo repozitorijuma. Ako ih imaš, stavi ih u koren projekta.

```powershell
.\src\Replay.exe '.\Screen Recording 2026-12-26 170026.mp4' --check-aim
.\src\Replay.exe '.\Screen Recording 2026-12-26 161249.mp4' --check-loop
.\src\Replay.exe '.\Recording 2026-12-26 155624.mp4' --check-bot
.\src\Replay.exe '.\20261226-1426-41.6858259.mp4' 1342 --check
```

Opcija `--check-aim` proverava dve runde iz snimka verzije 1.4. Prati pet grešaka u prepoznavanju boje tokom bljeska i tri bacanja za srednji dimnjak koja su sa leve ivice otišla ulevo. Proverava da bot tokom bljeska preskoči zaklonjene poklone, a u sva tri slučaja za sredinu predloži rano bacanje ukoso udesno. Snimak prikazuje posledice starih poteza, pa se iz njega ne može izračunati koliko bi poena nova verzija osvojila.

Opcija `--check-loop` proverava prelaz sa rezultata na novu rundu. Posebno testira 99.999, 100.000, 111.111, 113.482, 134.176, 143.190 i prazan rezultat u memoriji. Za F10 proverava različite početne pragove, početak u drugom tabu, izjednačenje, prednost rezultata iz reda „Ti“, kašnjenje potvrde, ponovni pokušaj, prekid i 1.000 simuliranih promena taba. Opcija `--check-bot` proverava snimak igre pri 30 kadrova u sekundi, a `--check` prvi snimak pri 15 kadrova u sekundi. Svaki od ta dva snimka ima 22 označena kadra. Dimnjaci su numerisani sleva nadesno od 1 do 3.

Test čita video i predlaže poteze bez korišćenja miša. Posebne provere simuliraju rano bacanje, prioritete, promenu boje, ponovljeno hvatanje i čuvanje statistike u privremenom fajlu. Provera bodovanja koristi vremena 40 bacanja iz snimka stare verzije. Za potvrdu preciznosti novih poteza potrebna je nova runda.
