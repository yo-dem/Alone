# Architetture, rovine e villaggi

Cronaca delle richieste e dei giudizi dell'utente. In ordine di scrittura, non sempre di data; `[gg/10]` è il giorno di ottobre 2026. Una voce può superare quelle prima: conta l'ultima.

- [16/10] Giudizio: **"il modello mi è sembrato privo di carattere. Un giocattolo"**; ha chiesto **le collisioni ai muri** (fatte: si
  entra solo dalla porta, larga 0,8 m) e se sia complesso un villaggio nello stile della foto del pacchetto.
  Gli ho stimato circa una settimana (texture vere, case con carattere, villaggio, interni) e proposto prima una sola
  casa ricalcata sulla foto: **"sì"**. Fatta: texture vere del pacchetto (array sull'unità 15), casa a due piani a scala
  piena (pianterreno di pietra, piano a graticcio, ante aperte, balcone, tetto lungo con comignolo, cordolo). Da giudicare
  prima di proseguire con le altre case e il villaggio.
- [16/10] Poi **"prova il villaggio"**: fatto, cinque case diverse (1-2 piani, pietra o intonaco, balconi) ai lati di una strada
  lastricata di 34 m, carri, casse, steccati, a 30 m dalla partenza. Da giudicare.
- [8/10] Direzione emersa dal brainstorming dell'8 ottobre 2026 (ancora da consolidare, l'utente era "nel
  pallone"): gli piace trovare un posto, un villaggio, esplorarlo, trovarci storie e oggetti utili o
  meno "che altrove non troverei", e una macchina grossa che volendo si fa muovere (nave,
  mongolfiera). Riferimenti citati da lui: Fallout 3/4, Tomb Raider. I villaggi li immagina "come
  dei lego", con tante forme per blocco da permettere belle architetture. Piano approvato a passi:
  1) lastra e scala (fatto l'8 ottobre: tasto Q, la forma si vede in mano, ogni forma costa un
  blocco; non ancora provato dall'utente); 2) pilastro, parete sottile, due o tre materiali nuovi
  (intonaco, tegola, legno scuro); 3) salvare una costruzione come modello e piantare il primo
  villaggio; 4) il cuneo per i tetti, se i gradoni non bastano. Chiedere prima di ogni passo.
  Proposte mie non ancora confermate: villaggi abbandonati, la macchina come casa, gli oggetti
  unici esposti a bordo.
  Lo stesso giorno l'utente ha temuto una "piega semplicistica dove i villaggi sono scatole, senza
  alcuna bellezza architetturale" e ha chiesto di essere smentito: ho costruito un villaggio vicino
  alla partenza (`ALONE_VILLAGE=1`: torre campanaria con scala a chiocciola e cristallo, sala con
  portico, casa a sbalzo, casetta, capanna, pozzo, portale, lanterne), anticipando mensola, palo e
  i tre materiali (intonaco, tegole, assi). **Non ancora giudicato dall'utente**: la bellezza delle
  architetture è il criterio con cui guarderà ogni villaggio, non la quantità. Costa circa mezzo
  millisecondo a fotogramma quando è tutto in vista (da ridurre disegnando ogni faccia come un
  solo quadrato). Restano da fare: storie e oggetti nelle case, parete sottile, cuneo, salvare una
  costruzione fatta in gioco come modello.
- [8/10] Sempre l'8 ottobre l'utente ha chiesto: più tipi di blocco se il metro limita, diversi materiali,
  cura ("pavimenti con piastrelle o legni diversi da quelli per il soffitto, armonia nelle
  costruzioni, maggiore risoluzione per le texture"). Fatto: ogni faccia porta il disegno del suo
  materiale a 16 texel per metro (prima erano 4 quadratini), nove forme (in più parete sottile,
  trave, falda e angolo di falda), sette materiali in più (mattoni, pietra squadrata, selciato,
  piastrelle, parquet, ardesia, legno dipinto), villaggio rifatto con un solo modo di costruire
  (basamento in pietra, telaio scuro con intonaco arretrato, tetti a falda vera, tegole sulle case
  e ardesia sul resto, persiane verde acqua, pavimenti diversi dai soffitti). **Da giudicare
  dall'utente.** Cura e armonia sono il metro: meglio pochi edifici rifiniti che tanti generici.
  Primo ritocco concordato ("sì partiamo da lì"): il legno scuro pesava troppo, quindi soffitti in
  assi chiare su travi scure e fascia d'intonaco sotto le gronde al posto del cordolo scuro. Restano
  nella mia lista: porte senza anta, materiali del villaggio ottenibili solo smontandolo, nessuna
  storia né oggetti da trovare. I timpani sono stati sistemati su richiesta ("vai col secondo
  punto"): l'intonaco ora arriva alle tegole senza buchi; resta un dentello di mezzo metro, che è
  lo spessore del tetto.
- [8/10] **Cambio di mentalità dell'8 ottobre 2026 (decisione dell'utente, dopo aver visto il villaggio a
  blocchi rifinito): "continua a non piacermi, stiamo facendo Minecraft".** Il limite era che le
  costruzioni dovessero poterle creare anche lui: quel limite va tolto. Le cose che si trovano nel
  mondo si esplorano soltanto, non si distruggono né si costruiscono; non devono essere per forza
  di blocchi né "craftabili da zero". Scavo e costruzione restano solo nei pinnacoli, per farsi
  ogni tanto un rifugio, e "potrebbe presto diventare una meccanica obsoleta". Vuole trovare "già
  un vero castello o un vero villaggio". Riferimenti dati: un tempio colossale invaso dal verde
  con un grande rosone circolare e una statua gigantesca; le rovine Dwemer di Elder Scrolls Online
  (archi e pilastri massicci di pietra, fregi di bronzo, statue, lanterne). Quindi: scala
  monumentale, rovina, ornamento, niente estetica da gioco a cubetti. Non proporre più forme o
  materiali di blocchi per le architetture; il villaggio a blocchi non è piaciuto.
  Risposte dell'utente al piano: sì al corredo di pezzi generato dal codice (i modelli importati
  solo più avanti, per le statue); cosa fare per primo l'ha lasciato a me; il villaggio a blocchi
  andava eliminato e sostituito "con questi nuovi esperimenti". Fatto lo stesso giorno: una rovina
  monumentale vicino alla partenza (`ALONE_RUIN=1`), un fronte di tempio con scalinata, colonnato
  scanalato, grande arco, anello luminoso, torri, sala a cielo aperto con un cristallo in fondo.
- [8/10] Giudizio dell'utente sulla prima rovina (8 ottobre, dopo averla vista di notte in gioco): "credo
  sia la direzione giusta". Ha chiesto altre costruzioni in zona, percorribili all'interno con
  scale, e di eliminare la compenetrazione fra pietra e terreno alla base (da un suo screenshot).
  Fatto: il terreno sotto le architetture ora viene spianato, e attorno al tempio c'è un recinto
  con porta e mura camminabili, viale di colonne, torre a quattro piani da salire fino al tetto,
  archivio con scalone e galleria. Da giudicare. Mancano ancora: vegetazione sulla pietra (c'è
  solo muschio dipinto), statue, rovine altrove nel mondo, storie e oggetti.
- [03/11] **"La finestra sfonda il tetto. Sistema per esempio facendo in modo che dalle finestre si crei un altro tettuccio. Deve valere per tutte le case che hanno questa situazione"** (con due screenshot). Il caso: la finestra di sopra delle case a due piani, sulla facciata, con le sue pietre arrivava circa 35 cm oltre la gronda. Alla mia domanda (abbaino, finestra più bassa o piano più alto) ha scelto **l'abbaino**. Fatto in tutte le case a due piani: sopra la finestra il muro sale di mezzo metro e finisce in un frontone di pietra, un tettuccio a due falde di assi entra nel tetto grande lungo i compluvi; il tetto grande e la trave della gronda si fermano sotto. Prima prova: tetto grande tagliato a rettangolo con fianchi alti di pietra, dall'alto si vedevano strisce chiare; rifatto a compluvi. Visto di fronte e dall'alto; non visto da vicino né di notte; la trave di colmo accorciata dopo l'ultima foto. Da giudicare.
- [03/11] **"C'è un palo di illuminazione proprio di fronte a una porta. Questo per regola non deve mai accadere."** Fatto: davanti a ogni porta del borgo (torre e case) una striscia di 3,2 m di larghezza fino a 9 m (oltre il viale) resta libera; un palo che ci cadrebbe si sposta di 2,5 m lungo il viale, o non c'è. Al seme 1337 ce n'era uno davanti alla terza casa. Verifica nuova su 4 semi (senza la regola fallisce).
- [03/11] Poi: **"qualche muretto, nello stile delle pietre usate per le case, con mattoncini che escono per dare tridimensionalità e una parte sommitaria di un materiale diverso. I muretti devono essere usati per circondare il villaggio e alcuni devono essere diroccati un po' come quello della torre"**. Fatto, solo per il borgo sotto La Torre (non per le casette accanto alle altre torri: scelta mia, da chiedere): un recinto dagli spigoli della torre (a destra continua il suo muro diroccato), ai lati delle case a circa 16 m dal viale e oltre l'ultima casa, con un varco dove esce il viale fra due pilastri di pietre grandi. Muretto di 1,3 m del pietrame delle case, pietre più scure che sporgono dalle due facce, in cima lastre di ardesia (quella dei tetti). Circa un tratto su due, ogni 14-30 m, è crollato a blocchi fino a un terzo dell'altezza, con pietre ai piedi. Si interrompe dove passa un sentiero, sull'acqua e davanti alle porte. Visto dall'alto (recinto e varco) e da lontano, da terra (pietre sporgenti e lastre); **non visti da vicino i tratti crollati né i pilastri, né di notte; FPS non misurati** (circa 1.000 pezzi in più sulla torre). Da giudicare.
- [03/11] Sui muretti: **"il muro è troppo regolare. Gli angoli vanno un po' smussati e più parti devono essere sfondate o parti più lunghe. Poi alcune altezze ogni tanto devono cambiare"**. Fatto: ho inteso "angoli" come gli angoli del recinto, ora curve di circa 2,6 m per lato; i lati piegano un poco ogni 7-11 m (fino a 60 cm fuori linea); l'altezza cambia a tratti di 3-7 m (a volte 20-40 cm più bassa o 18-35 cm più alta); crolli più frequenti e più lunghi (7 su 10, ogni 7-18 m, lunghi 2,5-8 m), molti fino a terra con pietre nel varco. Visto dall'alto e da terra a distanza; non visti da vicino i tratti crollati, gli angoli né i pilastri, né di notte; FPS non misurati. Se "angoli" voleva dire gli spigoli delle pietre, è ancora da fare. Da giudicare.
- [03/11] **"Non mi piace il fatto che tu abbia provato a creare una curva dove c'erano angoli del muretto. Devono sempre essere angoli ma deve essere evidente che il tempo li ha particolarmente erosi, quindi almeno 2 su 4 devono essere un po' diroccati"**, poi **"all'interno delle mura ci deve essere una sorta di pavimentazione in pietre, che si mischia alla texture dell'erba attuale"** (con la foto di una città a cubetti a ventaglio, prati fra gli isolati). Fatto: angoli di nuovo vivi; due sempre e gli altri una volta su tre crollati a blocchi per 1,2-2,6 m da ogni lato, più bassi sullo spigolo; i lati continuano a piegare un poco. Il lastricato è dipinto sul terreno: cubetti grigi a ventaglio (ventagli di 1,5 m, file di cubetti di 15 cm) a chiazze larghe, pieno lungo il viale, che sfuma verso i muri; ai bordi delle chiazze i cubetti mancano uno a uno e l'erba cresce fra loro; dove è pieno niente erba. Circa metà del borgo è lastricata (prima prova il 70%: dall'alto un piazzale grigio, ridotto). Il viale ora è lastricato anch'esso (il 2/11 i ciottoli sul viale erano stati rifiutati: qui li ha chiesti dentro le mura). Visto dall'alto e da vicino (ventagli, cubetti sparsi nell'erba); non visto di notte né gli angoli crollati da vicino. FPS alla vista dall'alto sul borgo: 53 prima di muretti e lastricato, 51-53 dopo. Da giudicare.
- [03/11] Sul lastricato: **"troppo ordinato e troppo poco in rilievo. In più sembra che tu abbia creato una strada, io vorrei un effetto nello stile di come il pavimento si integra col terreno davanti il portone dell'immagine... con quel misto di verde e marrone"**. Fatto: non più lungo il viale ma davanti a ogni porta (torre e case, 3-9 m, bordi sfrangiati) e a chiazze sparse, circa il 40% del borgo; i ventagli deformati, ogni cubetto con misura, fuga, angoli smussati e tinta sua (qualcuno macchiato di terra o muschio), uno su otto mancante anche nel pieno; in rilievo con la luce (3,5 cm, fino a 30 m). Attorno e a chiazze proprie terra bruna senza erba, verdastra di muschio in punti, col prato fra le chiazze. Prima prova della terra: il colore del sentiero scurito, risultava paglia gialla; ora un marrone suo. Visto dall'alto e davanti al portone della torre. **Davanti alla torre resta molto del cortile giallo chiaro degli edifici** (chiesto il 28/10): da chiedere se toglierlo o ridurlo dentro le mura. Non visto di notte; FPS dopo questi ritocchi non misurati. Da giudicare.
- [03/11] **"Quel pavimento non mi piace. Esteticamente non mi convince. Eliminiamolo e lasciamo il sentiero, al limite aggiungiamo qualche sasso ai bordi dei sentieri, maggiormente sugli angoli, sempre di dimensione diversa e non regolarmente spaziati"**. Fatto: tolti lastricato e terra bruna (il terreno torna com'era prima, sentiero e cortili); sassi lungo i due bordi del viale e dei vialetti delle case, appena fuori dal bordo, a distanze irregolari (per lo più 0,4-2,2 m, ogni tanto un vuoto di 3-7 m), da 12 a 60 cm, e dove un vialetto incontra il viale 3-6 sassi in ciascuno dei due angoli, il primo più grosso; anche nei borghi accanto alle altre torri. Sono i sassi tondi grigio-lilla del mondo. Prima prova: nessuno si vedeva, il cortile senza erba attorno alle case li toglieva tutti; poi troppo piccoli (8-50 cm), ingranditi. Visto lungo il viale dalla porta della torre; non visto di notte né gli angoli da vicino. Da giudicare. Lastricato a ventaglio: da non riproporre.
- [03/11] **"Utilizzando tutte le prescrizioni che conosci, allarga il villaggio principale, crea altre 4 case con dettagli differenti ma una base simile, uniscile alle altre attraverso i soliti sentieri e allarga le mura o cambiane la forma se necessario"**. Fatto: le tre case lungo il viale restano com'erano; due vicoli dritti escono ad angolo retto dal viale, uno per lato, ognuno con una casa in fondo che lo guarda (il vicolo finisce alla sua porta) e una a lato col suo vialetto. Sentieri come il viale (un po' più stretti, 1,8 m), coi sassi ai bordi; mai più di tre sentieri per incrocio, niente davanti alle porte, niente case sui sentieri del mondo. Le mura, su ogni lato con un vicolo, escono a bastione attorno alle sue case e rientrano dopo (restano angoli vivi, crolli e altezze come prima). Stessa base (la casa della torre, uno o due piani, scala, veranda, abbaino), dettagli diversi per casa: 1) comignolo di pietra sul retro e persiane di legno aperte; 2) tettoia di assi sopra la porta su due puntoni e botti accanto alla porta; 3) legnaia con tettoia sul retro e comignolo; 4) persiane, tettoia e casse impilate. Tettoia solo sulle case a due piani (sotto la gronda di un piano si perderebbe), quindi quelle due case hanno due piani; la finestra davanti ha la persiana solo a destra (a sinistra c'è la torcia). Al seme 1337 ci sono tutte e 7 le case: un sentiero del mondo attraversa il viale fra le prime due case e la partenza occupa un lato, quindi i vicoli escono dopo la terza casa e il viale si allunga (borgo circa 62 × 72 m). Su altri semi a volte c'è posto per un solo vicolo (5 case). Visto in gioco dall'alto e davanti alla quarta casa (tettoia, casse, abbaino); **non visti comignoli, legnaia, persiane da vicino e botti, né di notte; FPS non misurati** (finiti gli avvii della sessione: due sprecati per una foto nera in Debug). Numeri miei. Da giudicare.

[03/11] **Altri 5 avvii concessi per verificare il borgo allargato.** Visti in gioco: comignolo e legnaia sul retro della terza casa (la legnaia quasi nascosta dall'erba alta dentro le mura), tettoia e botti alla porta della seconda, il borgo di notte (finestre accese, torce spente finché il giocatore non le accende). Le persiane si distinguono appena: sottili e scure contro la pietra; il comignolo è un fusto squadrato, da guardare con la regola "niente spigoli verticali vivi". **Prestazioni: nel borgo di notte 207-218 FPS prima, 155-158 dopo (circa un quarto in meno)**, causa non ancora cercata (circa 4.000 pezzi in più). Da giudicare.
