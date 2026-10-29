# Memoria per Claude

Regole e preferenze emerse lavorando al progetto (prima col nome in codice Mine), da tenere
a mente in ogni sessione. Il funzionamento del codice è descritto in CLAUDE.md; qui solo ciò che
non si ricava dal codice.

## Come lavorare con l'utente

- **Rispondere sempre in italiano.** Anche le stringhe di gioco (HUD, menu) e il README sono in
  italiano; codice, commenti e CLAUDE.md in inglese.
- **Fare commit alla fine di ogni lavoro, senza chiedere. Non fare mai push**: lo fa l'utente
  (salvo richiesta esplicita per quella volta). Messaggi di commit in italiano, nello stile della
  storia, con la riga `Co-Authored-By`.
- Altre persone (o l'utente da un altro computer) pushano sullo stesso ramo: prima di iniziare un
  lavoro fare `git fetch` e, se il remoto è avanti, `git pull --rebase`. Se compaiono commit non
  propri, lavorarci sopra senza toccarli.
- Prima di dire che qualcosa funziona, verificarlo con screenshot o misure; dire chiaramente ciò
  che non si è potuto provare (es. animazioni, input del giocatore).
- L'utente preferisce soluzioni semplici: se una cosa diventa "macchinosa" la fa togliere
  (es. lo spessore 3D del titolo). Proporre, non complicare.
- Quando l'utente chiede "come possiamo fare?" rispondere con un piano e chiedere conferma
  prima di azioni grosse o verso l'esterno (repository, rinomini).
- **CLAUDE.md deve restare corto** (richiesta del 6 ottobre 2026, per non sprecare token: viene
  letto a ogni sessione): solo ciò che serve sempre. Il funzionamento di ogni parte sta in
  `docs/engine/` (un file per area, da leggere e aggiornare quando si tocca quell'area), le misure
  passate in `docs/engine/verification.md`. Niente cronaca dei tentativi in CLAUDE.md.
- Il 6 ottobre 2026 l'utente ha dato carta bianca per: spezzare `Game.cs`, la tappa 1 del design in
  forma minima, le verifiche headless, lo snellimento di CLAUDE.md. Non vale come via libera
  permanente per rifattorizzazioni grosse: chiedere come sempre.

## Verifiche e misure (macOS, MacBook Air M1)

- Prima di ogni commit: `dotnet build` e `dotnet run --project tests/Alone.Checks` (verifiche
  senza finestra, circa 6 s). Dopo aver toccato i materiali del terreno (shader o `GroundMaterials`):
  `ALONE_SAVE=none ALONE_CHECK=groundmap dotnet bin/Debug/net10.0/Alone.dll`.
- Lanciare il gioco sempre con un limite di tempo, così un blocco non resta appeso:
  `ALONE_SAVE=none ALONE_SHOT=file.png ALONE_SHOT_AT=16 perl -e 'alarm 50; exec @ARGV' dotnet bin/Debug/net10.0/Alone.dll`
- **Fino a 5 avvii del gioco per ogni sessione di modifica** (aggiornamento del 20 ottobre 2026: prima la regola era
  un solo avvio, per la frase del 15 ottobre "ho dovuto chiudere tutto a causa dei tuoi continui avvii del gioco").
  Ogni avvio va motivato (uno screenshot, o una misura che raccolga tutto in quel lancio) e non va ripetuto
  senza ragione. Il conteggio riparte a ogni nuova sessione di modifica. Per il resto bastano `dotnet build` e le verifiche headless. Questa regola
  prevale sui confronti prima/dopo con più lanci descritti sotto.
- **Le prestazioni sono il centro di ogni verifica** (ribadito il 6 ottobre 2026). Ogni modifica
  va confrontata prima/dopo in Release sulle stesse viste (partenza, bosco, lago, riva, menu), con
  il commit precedente compilato in un `git worktree` a parte, e i numeri riportati all'utente.
  Mai lanciare il gioco o build mentre l'utente potrebbe star giocando: due istanze sulla stessa
  GPU dimezzano gli FPS (64 → 30 circa) e sembra una regressione. Avvisare prima di misurare.
- Misurare con `ALONE_FPS_LOG=1 ALONE_NO_VSYNC=1`, confrontando con `ALONE_SKIP=water` (o altri
  passaggi): i tempi GPU per passaggio (`ALONE_GPU_PROFILE=1`) su Apple sono poco affidabili.
- In zsh una variabile con dentro "A=1 B=2" non si spezza: passare le variabili d'ambiente una per una.
- Viste di prova usate spesso:
  - lago a tutto schermo (prestazioni dell'acqua): `ALONE_POS=-673,-188 ALONE_HEIGHT=35 ALONE_PITCH=-0.3 ALONE_YAW=0`
  - riva vicina (spuma, acqua bassa): `ALONE_POS=-716,-258 ALONE_HEIGHT=4 ALONE_YAW=4.15 ALONE_PITCH=-0.45`
  - partenza (prateria vicino al lago): nessuna posizione; `ALONE_HEIGHT=6 ALONE_PITCH=-0.45` mostra la riva.
  - `ALONE_HEIGHT` conta dal terreno: sopra un lago profondo si finisce sott'acqua.
- Per capire dove uno shader fa qualcosa, colorare temporaneamente di rosso/verde i pixel
  interessati, fotografare e ripristinare il file.
- Le unità texture sono condivise fra passaggi: l'unità 0 tiene la mappa delle ombre, quindi un
  passaggio che lega altro all'unità 0 deve usarne una propria (bug già capitato con la
  simulazione delle onde: l'oggetto in mano sfarfallava).

## Decisioni e gusti dell'utente

- 17 ottobre 2026: **rimuovere le casette di prova**, generare sentieri casuali verso **radure con
  antiche rovine di templi**, scheletri che **attaccano uno alla volta** e duelli meno impacciati.
  Richiesta esplicita di cercare come fanno altri videogiochi. Riferimenti consultati: guide
  ufficiali di Ghost of Tsushima e God of War Ragnarök (segnali, parata a tempo, schivata e
  contrattacco). Implementati templi e sentieri dal seme anche lontano dalla partenza; tolti
  villaggio e sua spianatura. Duello con turni globali, avversari sull'anello esterno, preparazione
  leggibile, affondo che blocca la direzione e recupero; clic per concatenare tre fendenti,
  destro per guardia/parata, Spazio+direzione per schivare quando un nemico è vicino. Colpi pesanti
  segnalati e da schivare, contrattacco premiato, nessuna schivata casuale di un colpo già arrivato.
  Scelte e bilanciamento **ancora da giudicare nell'uso dell'utente**, non approvati.
  **Rifiutato:** "non mi piace per niente", "troppo complesso", fendenti "frenetici" e poco chiari.
  Nuova richiesta esplicita: **lo scheletro arriva e al contatto fa male; il clic deve mostrare
  nettamente un fendente**; fare test. Tolti parata, schivata, combo, affondi automatici e indicatori
  di tempi. Unificata la spada in un solo gesto completo di 0,85 s per clic, senza coda né ripetizione
  tenendo premuto e con lo stesso ritmo nelle due visuali; ogni impatto valido ferisce e fa
  indietreggiare lo scheletro. Danno al contatto distanziato di 1,25 s; uno si avvicina, altri aspettano.
  Nuova versione da giudicare giocando: **non riproporre il sistema di duello rifiutato**.
  Richiesta successiva: **avviare di notte vicino agli scheletri**, animazione della loro spada,
  contraccolpo molto più forte e **aggancio automatico** del nemico vicino. Implementati fendente
  nemico al contatto con danno al passaggio della lama, volo di 2,4 m, bersaglio stabile da ogni
  direzione e avvio di pratica interattivo. Resta il comando semplice: un clic, un fendente.
  **Rifiutato l'aggancio persistente:** "troppo forte", "non mi ci devo bloccare". Nuova richiesta:
  aiuto a girarsi **solo quando si sferra il fendente** se il nemico è vicino, visuale libera;
  **eliminare le rovine a fine sentiero**; tagli laterali e dall'alto, reazioni varie, colpi forti
  che abbattono lo scheletro **a faccia in su**, poi rialzata e inseguimento. **Tenere premuto
  carica la forza con una barra, rilasciare sferra il colpo.** Avvio richiesto ancora di notte
  vicino agli scheletri. Non reintrodurre il blocco automatico continuo della telecamera.
  Poi "ci siamo quasi": mantenere questa direzione, migliorare la reattività e accelerare il
  secondo colpo aumentando il ritmo **dopo un colpo a segno**. Togliere la parola **FORZA**:
  **lasciare solo la barra**, senza etichetta né percentuale. Bonus temporaneo e limitato,
  senza tornare ai fendenti frenetici o all'aggancio continuo rifiutati.
  Richiesta successiva: **sinistro = fendente orizzontale ampio e ben visibile, destro = verticale**.
  **Alternando i due tasti il ritmo deve essere molto rapido**; ripetendo lo stesso tasto resta
  quello precedente, incluso il bonus dopo un impatto. La carica resta su entrambi i tasti senza
  cambiare direzione. Con la spada il destro serve quindi al taglio, non alla visuale libera.
  Implementati due tagli scelti, alternanza a 2,4x anche a vuoto e passaggio laterale più leggibile.
  20 ottobre 2026, cambio di idea: **un solo tasto, il sinistro; il destro torna visuale libera**.
  **Un clic rapido durante il fendente deve dare subito un secondo colpo**, annullando l'animazione
  precedente e riprendendo il colpo da capo. Fatto: il clic riavvia il fendente orizzontale appena la
  lama è passata (scelta mia: un clic prima dell'impatto aspetta l'impatto, così nessun colpo va perso);
  la carica piena resta il colpo dall'alto. Da giudicare.
  Poi, lo stesso giorno: **effetti di luce durante i fendenti e scintille della spada sul bersaglio**;
  **gli scheletri si alternano: mai insieme, a volte uno sostituisce l'altro**; **di notte sorgono a
  caso attorno al personaggio, a una certa distanza**, e **all'inizio non si accorgono del giocatore,
  a meno che non ci passi vicino mentre sono girati verso di lui**. Fatto (numeri miei): scia azzurrina
  della lama con luce che illumina attorno, scintille arancio e lampo caldo all'impatto; cambio di
  turno con probabilità 35% dopo ogni colpo o respinta (sempre dopo 3 colpi o a terra); gruppi di 1-3
  a 30-45 m, che vagano entro 8 m e si accorgono entro 9 m in un cono di ±60° o se colpiti. Non più
  legati ai boschi. Da giudicare.
  Poi: **niente raffica continua di fendenti**: su sua proposta il clic riavvia il colpo solo dopo
  l'**80%** dell'animazione (prima viene ignorato, non messo in coda: scelta mia); **lo scheletro in
  difficoltà rompe l'ingaggio, scappa a nascondersi e poi torna subito ad attaccare**, con
  **rigenerazione** che renda utili le fughe. Fatto (numeri miei): fuga sotto il 40% di salute, al
  massimo due volte, dietro un tronco lontano dal giocatore; nascosto guarisce 1,2 colpi al secondo e
  torna all'80% (o dopo 12 s, o subito se lo si trova); fuori dalla fuga 0,35 al secondo dopo 2,5 s
  senza colpi. Da giudicare.
  Giudizio: **"ottimo"** (spada all'80% e fughe approvate per ora). Poi: **colpo critico più facile**;
  tenendo premuto a volte la barra non si caricava (la pressione durante un fendente andava persa).
  Ora la pressione tenuta durante un fendente carica, la barra si riempie in 0,6 s (era 1,1 s) e il
  colpo che abbatte vuole la barra piena, che pulsa (prima bastava il 65%: scelta mia). Da giudicare.
  Poi, sua proposta: **parata col destro** (con la spada in mano; con gli altri attrezzi il destro resta
  visuale libera): niente danno dallo scheletro davanti, ma **restando in parata troppo a lungo un altro
  arriva da dietro**; e **catena di clic** (il vecchio no alla parata del 17 ottobre riguardava il sistema
  complesso: questa è voluta da lui, minima, senza tempi né resistenza). Fatto: guardia frontale di ±70°,
  dopo 1,5 s uno gira alle spalle; catena orizzontale, diagonale, affondo (un orizzontale "da sinistra"
  non esiste nel pacchetto). Posa di guardia presa dal fendente diagonale (quella del pacchetto alza lo
  scudo col sinistro); da dietro la lama si vede poco. Contrattacco dalla guardia, affondo in corsa e
  colpo in salto proposti e non chiesti per ora. Da giudicare.
  Giudizio: **la parata deve abbassarlo e mettere la spada davanti al viso con la punta verso sinistra**;
  la catena a raffica mostrava solo due tipi, **manca del tutto il colpo da destra a sinistra**. Fatto:
  accovacciata e lama orizzontale verso sinistra (davanti al mento: il braccio del modello non arriva
  più avanti del viso); rovescio da destra a sinistra (l'orizzontale riprodotto al contrario), catena di
  quattro (orizzontale, rovescio, affondo, diagonale) e mezzo secondo in più per proseguirla. Da giudicare.
  Giudizio: **posizione della spada rispetto al viso "perfetta"** (non toccarla); **la postura accovacciata
  non è realistica: piegato in avanti, guardingo**; **ricevere colpi deve spingere indietro** come accade
  agli scheletri; **il rovescio parte in alto a destra e finisce in basso a sinistra**; movimenti
  **realistici e reattivi**. Fatto: busto in avanti di 0,4 rad con la testa che guarda avanti, ginocchia
  meno piegate; spinta di 1 m a colpo preso (0,45 m se parato) con una reazione del corpo; rovescio
  diagonale costruito sul passaggio orizzontale al contrario col braccio alzato all'inizio. Da giudicare.
  Giudizio: **il busto non si piega quasi per niente e l'altezza in guardia è la stessa**: "accentua
  moltissimo", "quantomeno rendilo visibile"; **il rovescio non si vede affatto** (sembrava quasi
  verticale); **il colpo forte non deve essere solo dall'alto: a caso come gli altri** (mai deciso che
  fosse verticale). Regola: le pose vanno rese ben visibili da dietro, non accennate. Fatto: ginocchia
  piegate a fondo (bacino giù quanto i piedi salgono, calcolato sullo scheletro), busto 0,75 rad avanti;
  rovescio con torsione del busto e braccio da alto a destra a basso a sinistra, più largo; colpo forte
  a caso fra dall'alto, orizzontale, rovescio e diagonale, mai lo stesso due volte di fila. Da giudicare.
  Giudizio: **"ottimo"** (guardia, rovescio e colpo forte casuale approvati per ora). Poi: **ucciso da uno
  scheletro il personaggio cade a terra, sprofonda come loro e riappare al punto di partenza**. Fatto
  con gli stessi tempi degli scheletri (caduta 0,8 s, a terra, sprofonda nell'ultimo 1,3 s di 4,5).
  Poi: **"se continuo a spammare colpi voglio vedere un continuo flusso di colpi rapidi, assortiti"**
  (supera la regola dell'80% che ignorava i clic anticipati: ora il clic resta in attesa e parte
  all'80%) e **il rovescio deve partire con la punta verso l'esterno**, non verso l'interno. Fatto:
  colpi leggeri a caso fra i quattro, mai uguali di fila (sostituisce la catena fissa), in sequenza a
  ritmo 1,6; rovescio che parte con la spada sopra la spalla destra, punta in fuori. Da giudicare.
  Poi: **la barra del colpo forte interferiva con lo spam**: la carica (e la barra) parte solo dopo
  **mezzo secondo** di pressione; lasciando prima è un colpo leggero. Fatto. Da giudicare.
  Giudizio: **"ottimo"**. Poi, richiesta sua (supera il no del 17 ottobre a parate e schivate, che era
  il sistema complesso del giocatore): **anche gli scheletri parano ogni tanto, come me; parato il mio
  colpo fa il 50% del danno, ma c'è; a volte schivano o mi girano attorno per prendermi alle spalle o
  di fianco**. Fatto (numeri miei): al fendente quello davanti para nel 30% dei casi o schiva nel 20%
  (non più di una volta ogni 1,5 s); il colpo forte rompe la parata; l'attaccante nel 35% dei casi
  prima gira di fianco o alle spalle. Da giudicare.
- 21 ottobre 2026: chiesto se esistesse un modello con più animazioni; scaricati da me (su sua richiesta:
  "non puoi scaricare tu i pacchetti?") KayKit Character Animations 1.1 e Adventurers 2.0 Free, entrambi
  CC0: 131 animazioni per il nostro scheletro, ma **nessun colpo di spada nuovo** (la mischia è quella che
  avevamo); nuove l'arco e le magie, schivate e corsa laterale, animazioni da scheletro, sedersi e
  sdraiarsi. Per altri colpi di spada resterebbe Mixamo o Quaternius da adattare in Blender (non
  installato). Poi: **prova dell'arco** confermata: tasto 4, tieni premuto il sinistro per tendere
  (barra), rilascia per scoccare verso il "+", frecce infinite che colpiscono gli scheletri e si piantano
  in terra o negli alberi. Fatto; i tasti di prova scalano di uno (5 stella, 6 pioggia, 7 neve, 8 volo).
  Da giudicare. Da dietro, in mira, l'arco si vede poco: proposta (non fatta) la visuale sopra la spalla.
  Giudizio: **"l'arco è tenuto al contrario"**: la corda guardava in avanti (il lato della corda del modello
  è -X, l'avevo preso per la pancia). Girato di mezzo giro sul suo asse lungo. Da riprovare.
  Giudizio: "ottimo"; ma **non si vede la freccia partire: il suo percorso deve essere ben evidente,
  quasi una freccia luminosa**. Fatto: scia di luce bianco-oro che sfuma in arancio (0,3 s) e una luce
  calda che viaggia con la freccia. Da giudicare.
  Poi (con sue foto): **a riposo la corda dell'arco attraversa le gambe** (suggerito: braccio più largo o
  arco ruotato, di profilo) e **una freccia scoccata debole vola in alto in modo innaturale: la direzione
  la danno lo sguardo e la crocetta**. Fatto: arco di profilo lungo il fianco (pancia in basso, corda in
  alto), braccio aperto di 0,3 rad; frecce lungo la linea della crocetta con al più 3° di alzo (le forti
  arrivano al +, le deboli cadono prima). Da giudicare.
  Poi: **frecce più visibili dopo aver toccato terra**, **faretra di 10** e **recupero passandoci vicino come coi
  blocchi**. Fatto: piantate brillano lungo l'asta con un filo di luce che sale dalla coda e una luce calda attorno;
  contatore nel riquadro dell'arco; a 2 m volano nella faretra; quella che colpisce uno scheletro cade a terra (scelte
  mie: non si perde, e una persa in cielo torna da sola; niente salvataggio). Da giudicare.
  Poi: **"le frecce vanno troppo lontano, migliora la fisica del lancio parabolico"**. Fatto: resistenza dell'aria,
  velocità 12-34 m/s (erano 16-48), tiro pieno al massimo circa 60 m (erano oltre 200); la mira alza quanto serve
  al tiro pieno per cadere sulla crocetta (fino a 12°), i tiri deboli con lo stesso alzo cadono prima. Da giudicare.
  Giudizio: **"ancora troppo lontano. Un tiro piano si deve fermare a 5 metri circa"** (inteso: tiro debole, poco
  teso). Fatto: 9-30 m/s, aria più densa (0,02): debole 4-6 m, pieno in orizzontale 13 m, al massimo circa 45 m. Da giudicare.
  Poi: **arco nella mano destra** e **frecce più lente**. Alle mie domande: arco nella destra **solo a riposo** (tendendo
  passa nella sinistra, come vogliono le animazioni) e frecce **più lente e più corte**. Fatto: 7-24 m/s (debole circa
  4 m, pieno al massimo circa 38 m); a riposo la lanterna resta nella sinistra insieme all'arco. Da giudicare.
  Subito dopo: **"no, torniamo all'arco a sinistra come prima"** (non riproporre l'arco nella destra) e **un clic
  troppo breve deve far cadere la freccia quasi ai piedi**. Fatto: arco di nuovo sempre nella sinistra; velocità
  proporzionale alla tensione (24 m/s × tensione, almeno 1,5): un clic a un decimo di tensione la posa a circa 1 m. Da giudicare.
  Poi: **scagliata con più forza deve vedersi più veloce**; **luminosità a terra esagerata, meno evidente**; **deve
  conficcarsi negli alberi e negli eventuali blocchi**. Fatto: 42 m/s × tensione^1,5 con aria più densa (0,04: gittate
  quasi uguali, tiro pieno al massimo circa 40 m, clic sotto il metro); bagliore e luce delle piantate molto ridotti
  (visto in uno screenshot di notte); tronchi presi come cilindri lungo tutto il passo, e blocchi. Da giudicare.
  Poi: **le frecce forti attraversavano il tronco di alcune palme (le piccole)**: "non deve succedere". Causa: il
  tronco era un cilindro dritto alla base, le palme sono curve e inclinate. Ora si prova il tronco come è disegnato.
  Poi, **funzione nuova: con l'arco in mano il tasto destro avvicina la visuale, in prima persona, e la rotellina
  avvicina o allontana; movimenti molto lenti per la precisione**. Fatto (numeri miei): entrata e uscita in 0,2 s,
  2× all'inizio, rotellina fra 1,5× e 6× (ricordato), mouse a 0,5/zoom della velocità, arco nascosto nel mirino. Ho
  inteso "movimenti" come quelli della visuale, non la camminata. Con l'arco il destro non è più visuale libera. Da giudicare.
  Poi: **lo zoom deve puntare esattamente il punto della crocetta scelto al momento dello zoom**, con **vignettatura
  verso il nero** e **sfocatura radiale** attorno che focalizza sul centro. Fatto: entrando il personaggio si gira
  verso quel punto e la visuale lo tiene al centro anche durante il passaggio (scarto misurato circa 0,2 m); bordi
  sfocati verso il centro e scuri fino al nero (visto in uno screenshot). Da giudicare.
  Giudizio: **"davvero un ottimo lavoro"** (mirino che tiene il punto, vignettatura e sfocatura approvati); solo
  **chiudere meno sul nero: raggio di visione più grande del 50%**. Fatto: sfocatura e nero cominciano e finiscono
  a una distanza 1,5 volte maggiore dal centro.
  Poi: **i maialini si possono colpire con le frecce: la freccia resta conficcata e il maiale fugge più lontano del
  solito**. Fatto: la freccia segue il maialino finché non la si raccoglie passandogli vicino; fuga di 14-20 m nella
  direzione del tiro (di solito 3-5 m). Solo i maialini, non conigli e pulcini (scelta mia). Non visto in gioco. Da giudicare.
  22 ottobre 2026: **un clic istantaneo non deve scoccare subito: prima la posa da tiro**; e **la freccia non deve mai
  salire oltre la crocetta**: niente spinta sopra la croce, la gravità la fa solo scendere (gliel'ho spiegato e ha
  confermato: "sì mi torna"). Fatto: rilasciando prima della posa (0,55 s) la freccia aspetta la posa e parte con la
  tensione del rilascio; la freccia parte dritta verso il punto della crocetta, senza alzo (lontano cade sotto: si mira
  più in alto, come con un arco vero). Poi, sui maialini: **imbizzarrirlo un po'** e **freccia sempre in punti stabiliti**:
  da dietro sul gluteo esterno destro o sinistro, al corpo sul fianco destro o sinistro, in faccia o in testa sulla
  schiena. Fatto: quattro salti con scalciata e scarti a zigzag, punta appena dentro; corpo misurato sul modello (cubo).
  Visto in uno screenshot: freccia ritta sulla schiena, il maialino scappa con lei. Impennate viste solo nelle verifiche. Da giudicare.
  Giudizio: **"la freccia viene scoccata anche con un singolo brevissimo click. Non va bene"**; **colpi ai glutei più
  alti**; **aiuto alla mira quasi assistito** verso maialini e scheletri. Fatto: rilasciando prima della posa non parte
  nulla (la freccia resta nella faretra) e la tensione cresce solo da posa raggiunta (tiro pieno a 1,55 s dalla
  pressione: scelta mia, così appena in posa la freccia cade ai piedi); gluteo più in alto; la freccia tesa almeno al
  20% curva in volo fino a 1,6 rad/s verso il petto dello scheletro o il corpo del maialino entro 9° (numeri miei). Non
  visto in gioco, solo nelle verifiche. Da giudicare.
  Giudizio: **aiuto "troppo forte"**: **più discreto e non sempre attivo, "lasciamo ai giocatori l'idea di essere
  bravi"**. Fatto (numeri miei): solo tiri tesi almeno a metà, una freccia su due circa, corregge solo chi passerebbe
  entro 60 cm dal bersaglio, curva al massimo 0,6 rad/s. Da giudicare.
  Poi: **la freccia deve seguire la crocetta per un po', POI scendere per gravità** (scendeva da subito); **nel mirino
  nessun ritardo: l'arco è già teso, i colpi partono istantanei**. Fatto: per i primi 0,3 s × tensione niente gravità
  (tiro pieno dritto circa 9 m), poi entra in 0,15 s × tensione; nel mirino un clic scocca subito a piena tensione,
  dagli occhi lungo la visuale (fra due frecce restano 0,4 s per incoccare: scelta mia). Da giudicare.
  Correzione: **nel mirino non si spara "come fosse una pistola": si tende sempre l'arco con la barra della forza, solo
  senza il ritardo della posa**. Fatto: nel mirino la pressione salta la posa e la tensione cresce subito. Da giudicare.
  Poi: **"verifica che lo spawn degli scheletri avvenga in maniera del tutto simile a come avviene in minecraft"**.
  Confronto con la Minecraft Wiki: era diverso quasi in tutto. Ha scelto la mia proposta ("procedi come hai proposto
  tu"): copiati distanza (24-64 m, Minecraft arriva a 128), branchi fino a 4 sparsi di ±5 m, tentativi frequenti fino al
  tetto (che resta 9), niente nascite nella luce (la lanterna in mano: a 24 m e oltre non incide quasi mai; le frecce
  non sono più luminose), scomparsa subito oltre 64 m e a caso (2,5% al secondo) oltre 32 m dopo 30 s, di giorno nascite
  all'ombra fitta (circa il 2% del terreno: dove restano). **Tenuti**: fuga e sprofondamento al sole (niente fuoco),
  uscita dalla terra, tetto basso. Da giudicare.
  Poi: **la freccia nel maialino che cammina deve restare ben orientata anche quando cambia direzione**. Causa trovata
  (mia lettura): la freccia seguiva il maialino fermo e girato, ma non il corpo che le animazioni fanno ondeggiare
  (camminata, trotto, brucare). Ora la freccia segue il corpo come è disegnato. Non visto in gioco, solo nelle verifiche. Da giudicare.
  Poi: **frecce conficcate in modo aerodinamico, sempre con la coda verso dietro** (sulla schiena la coda guardava
  avanti) e **due o più frecce devono vedersi tali** (nello stesso punto sembravano una sola). Fatto: punta sempre in
  avanti nel corpo; le frecce successive si dispongono a spirale attorno al punto, con le code aperte a ventaglio
  (numeri miei). Non visto in gioco. Da giudicare.
  Poi: **"la fisica delle frecce non mi piace per niente"**: tirando fortissimo in alto contro un albero quasi a
  bruciapelo la freccia finiva alla base del tronco. Causa: la crocetta ignorava i tronchi e mirava oltre, e la
  freccia, che parte dalla mano (più in basso della visuale), incontrava il tronco subito, all'altezza della mano.
  Ora la mira si ferma sul tronco e la freccia va lì; con la mano dentro il tronco parte appena fuori. Volo invariato.
  Non visto in gioco, solo nelle verifiche. Da giudicare.
  Poi: **la barra della forza deve riempirsi subito dalla pressione, senza ritardi**; solo la freccia aspetta la posa
  ("la forza cosa c'entra?"). Fatto: la tensione cresce dalla pressione (piena in 1 s), rilasciare prima della posa
  (0,55 s) continua a non scoccare. Conseguenza: fuori dal mirino il tiro più debole è a circa metà forza (la freccia
  che cadeva ai piedi non c'è più). Da giudicare.
  Poi: **"a che serve la barra della forza se... qualsiasi sia la forza impressa questa si conficca esattamente dove si
  trova la crocetta?"**, analisi seria della fisica, **"prendi ispirazione totale da come avviene in minecraft"**. Causa:
  gravità spenta per 0,3 s × forza e aria fortissima: entro 10 m ogni tiro andava sulla crocetta. Fatto: frecce di
  Minecraft in scala col personaggio (0,7): gravità 14 m/s² da subito, aria 1% a tick, velocità 42 m/s × carica, carica
  (t²+2t)/3, dispersione dei tiri di Minecraft. Supera la richiesta "segue la crocetta per un po' poi scende". Gittata
  massima ora circa 89 m (prima circa 40, dopo i suoi "troppo lontano"): da giudicare. Non visto in gioco.
  Poi: **"non mi piace che le frecce sembrino incendiate. Devono essere visibili ma non con fuoco"** (non riproporre scie
  bianco-oro e arancio né luci calde sulle frecce). Fatto: scia bianco argento che sfuma in azzurro pallido, più sottile e
  meno intensa, luce fredda e debole. Non visto in gioco. Da giudicare.
  Giudizio: **"sembra sempre ci sia un fuoco... voglio solo che la freccia sia luminosa. non con un filo di fuoco, di un
  colore casuale"**. Avevo capito male (tolte tutte le scie, un colore diverso per freccia). Correzione sua: **"le frecce
  devono essere perfettamente visibili a terra essendo luminose. Non devono avere colori diversi tra loro ma sempre lo
  stesso. E' ammessa la scia luminosa mentre viaggiano"**. Regole: **un solo colore per tutte le frecce**, **ben visibili
  a terra perché luminose**, **scia solo in volo** (niente fili di luce sulle frecce piantate, niente toni di fuoco).
  Fatto: tutte ciano chiaro bioluminescente (colore scelto da me), piantate più brillanti con alone, scia sottile dello
  stesso ciano in volo. Non visto in gioco. Da giudicare.
  Giudizio: **"bene"** (frecce ciano uguali, luminose a terra, scia in volo approvate). Poi: **"elimina la regola che impone
  di aspettare prima di poter scoccare la freccia. Fallo esattamente come in minecraft"** (supera il "prima la posa" e il
  "clic brevissimo non deve scoccare" di oggi). Fatto come Minecraft: si scocca quando si rilascia, sotto un decimo di
  carica (circa 0,14 s) non parte nulla, e niente attesa di 0,4 s fra un tiro e l'altro. Da giudicare.
  Poi: **la freccia piantata a terra o su un maialino deve vedersi più grande**. Fatto: 1,6 volte (numero mio),
  ingrandita attorno alla punta, che resta dov'è entrata. Non visto in gioco. Da giudicare.
  Giudizio: **"non va bene. Nel maialino lasciala normale e a terra deve essere tutta più grossa e non solo più lunga"**.
  Fatto: nel maialino dimensione normale; a terra (e negli alberi, scelta mia) 1,6 più lunga e 2,8 più spessa, attorno
  alla punta. Non visto in gioco. Da giudicare.
  Poi: **"ho appena guardato in minecraft. La freccia è molto più grande e conficcandosi vibra. Riesci a farla
  IDENTICA?"**. Fatto con le misure di Minecraft, un blocco = un metro: 0,9 m di lunghezza, alette larghe 0,225, in volo e
  piantata (tre quarti fuori dal terreno), vibrazione di 7 tick appena si pianta. Nel maialino resta normale. Il modello
  resta quello KayKit (non le due immagini incrociate di Minecraft). Non visto in gioco. Da giudicare.
  Giudizio: **"sembra ok"** (misure di Minecraft e vibrazione approvate). Poi: **"Non serve sia luminescente. E'
  abbastanza grande da poterla vedere"**. Fatto: frecce coi colori del loro modello, senza luce propria né luce attorno;
  resta solo la scia in volo (ciano chiaro). Da giudicare.
  Giudizio: **"quasi perfetto"**; bug: avvicinandosi al maialino per raccogliere la freccia, questa diventava di colpo
  enorme sul maialino. Causa: raccolta, era disegnata con le misure da terra e restava agganciata al maialino fino a 2 s.
  Corretto: lascia subito il maialino verso la faretra, con la sua dimensione normale (verifica che riproduce il caso).
  23 ottobre 2026: **"la notte vedo gli scheletri nascere e sparire continuamente"**; di giorno nel bosco **al limite
  dell'ombra tremano** (volevano venire verso di lui e tornare indietro) e **si bloccano tra gli alberi fitti**. Fatto:
  nascono e spariscono solo fuori dalla visuale (oltre circa 80° da dove si guarda; visti restano); di giorno non
  escono mai dall'ombra, si fermano al limite rivolti verso di lui (prima uscivano, fuggivano dentro e si rigiravano);
  bloccati da un tronco, un muro o l'acqua lo aggirano tenendo un lato. Non visto in gioco, solo nelle verifiche. Da giudicare.
  Poi: **al sole gli scheletri subiscono danni, la barra della salute scende lentamente, diventano incandescenti, poi
  neri, ed esplodono in una nuvoletta di terra e ossa**; **di giorno non nascono affatto, nemmeno sotto gli alberi**;
  **di notte non devono apparire: li si vede percorrere lentamente i sentieri**, da soli, in due o in gruppi più
  numerosi, "come se avessero uno scopo", e **la nostra vista li rende ciechi di rabbia**. "Il resto per ora resta
  uguale"; chiede di **dare sempre riscontri durante il lavoro e dire cosa sembra poco bello o utile: collaborare**.
  Fatto (numeri e scelte mie): da salute piena bruciano in 12 s (barra arancio), arancio sempre più vivo poi nero,
  tremano 1,3 s e scoppiano in cubetti d'osso, carbone e terra con polvere; **bruciando continuano a inseguire**
  (non fuggono più all'alba; proposta l'alternativa di cercare l'ombra); **l'ombra fitta li protegge ancora** di
  giorno; di notte gruppi da 1 (40%), 2 affiancati (35%), 3-4 a file di due, a 30-80 m fuori dalla visuale, a circa
  0,64 m/s; a fine sentiero ne prendono un altro o tornano indietro. Visto in screenshot (giorno e notte). Problema
  detto all'utente: **solo il 36% della terra è entro 80 m da un sentiero**, altrove le notti sono vuote. Da giudicare.
  Giudizio: **"non mi piace l'effetto del colore negli scheletri morenti al sole"** (via l'incandescenza arancio e la
  carbonizzazione nera: non riproporle); **mentre bruciano smettono di pensare a lui e girano in tondo, in varie
  direzioni, prima di fermarsi ed esplodere**; **avvolgerli tra fiamme, poi scurirli mantenendo sempre la
  leggibilità**. Fatto: presi dal sole corrono in cerchi stretti cambiando verso ogni 0,7-2 s, avvolti da lingue di
  fuoco che restano indietro mentre corrono; si scuriscono fino a un quarto della luce (mai neri), gli occhi restano
  accesi; una volta presi fuoco non si spengono più, nemmeno all'ombra (scelta mia). Visto in screenshot di giorno e
  all'alba. La domanda sulle notti vuote lontano dai sentieri è ancora aperta. Da giudicare.
  Giudizio: **"ok"**. Poi: **gli scheletri che camminano senza averlo visto muovono i piedi troppo lentamente** per la
  loro velocità (fixare); **il panico deve essere molto più veloce e caotico** (fughe, giri in un senso, scarti a destra e
  a sinistra). Sulle notti vuote, **decisione sua: gli scheletri sono un incontro raro**, anche sui sentieri; il mondo
  avrà altre creature, e gli scheletri staranno sempre **vicino a strutture: sentieri, villaggi fantasma, torri** (da
  costruire). Quindi **meno frequenti anche sui sentieri e mai troppo vicini a lui**. Non proporre più di riempire
  le notti lontano dai sentieri. Fatto (numeri miei): passo intero e ritmo dei piedi proporzionato alla velocità
  (misurato dalla clip); panico a fasi casuali di fuga a 7 m/s, giri a 5,5 m/s, scarti a 5 m/s; il primo gruppo dopo
  22-150 s di notte, poi uno ogni 2,5-5,5 minuti, al massimo 5 vivi, mai sotto i 50 m. Trovato e aggirato un difetto dei
  sentieri (6 su 10 hanno tratti che tornano su sé stessi: invisibili sul terreno, ma un gruppo ci restava fermo).
  Visto in screenshot (marcia di notte, panico all'alba); il ritmo dei piedi visto solo di fronte. Da giudicare.
  24 ottobre 2026: **correggere alla fonte il difetto dei sentieri** e **"ho percorso moltissimi sentieri di notte e non ho
  trovato un singolo scheletro"**. Fatto: un sentiero non può più tornare quasi su sé stesso (curva massima 115° fra un
  passo e l'altro): da circa 80 sentieri su 120 a 0, e più sentieri arrivano a destinazione. Scheletri: nascevano solo
  fuori dalla visuale (dietro o ai lati) e chi corre li lasciava indietro senza vederli. Ora nascono più avanti possibile
  nella direzione in cui si va, anche nella visuale se lontani (oltre 95 m) o nascosti dal terreno, con la luce che si
  accende piano, diretti verso il giocatore 7 volte su 10; rarità invariata (circa 4 gruppi a notte). Simulato: correndo
  i sentieri una notte intera se ne incontrano 3 gruppi su 4; nel gioco vero, fermi alla partenza, uno è arrivato a 80 m
  entro 3 minuti. Non provato correndo nel gioco. Da giudicare.
  Poi: **ronde notturne più frequenti** e **bruciare più rapido: "era tutto perfetto", solo l'agonia dura la metà** (non
  toccare fiamme, panico, scurimento e scoppio). Fatto: primo gruppo entro 9-60 s di notte, poi uno ogni 1-2,5 minuti
  (erano 2,5-5,5), al massimo 7 vivi (erano 5); agonia da 6 s (erano 12), scoppio a circa 7,4 s. Simulato: 9 gruppi in
  una notte, 6 incontrati correndo i sentieri. Non visto in gioco. Da giudicare.
  Poi: **"quando sono in prima persona l'arco non è gestito. Devo vederlo"** (finiva fuori schermo). Fatto, come in
  Minecraft: a riposo in basso a sinistra, quasi verticale, curva e corda in vista; teso sale a sinistra del mirino con la
  freccia incoccata verso il centro dello schermo, la coda che arretra con la tensione, un tremito a tensione piena; in
  prima persona la freccia parte dagli occhi. Visto in screenshot (a riposo e teso). Limite: la corda del modello è rigida.
  Da giudicare.
  Poi: **"mostra l'arco dalla parte opposta e mostralo più grande in modo che possa essere nascosto il fatto che non si
  vedono le mani"**. Ho inteso "parte opposta" come il lato destro dello schermo (come in Minecraft). Fatto: a destra,
  specchiato, lungo 1,2 m, l'impugnatura sempre sotto il bordo dello schermo; teso, la freccia entra dal basso verso il
  mirino. Visto teso; a riposo visto solo a 0,95 m. Da giudicare.
  Giudizio: **"ok ma l'angolazione è sbagliata"**, con uno screenshot dell'arco di Minecraft in prima persona come
  riferimento (l'arco di piatto, la pancia verso il centro, la punta che pende a destra ed esce dal bordo destro poco sopra
  il centro). Rifatto su quelle misure (0,62 m, impugnatura in vista come in Minecraft, senza mano); teso si inclina in
  diagonale con la freccia sull'impugnatura verso il mirino. Visto a riposo e teso. Da giudicare.
  Giudizio: **"l'arco in prima persona non ha una posizione naturale. In più è troppo piccolo e si nota l'assenza della
  mano. Rendendolo più grande possiamo nascondere il fatto che non c'è una mano"**. Fatto: stessa angolazione di piatto,
  lungo più del doppio (1,4 m) e quasi dritto, impugnatura sempre appena sotto il bordo dello schermo: dall'angolo in
  basso a destra sale il flettente fino alla punta, con la corda accanto. Visto a riposo; teso l'ho visto troppo
  inclinato (flettente quasi orizzontale) e l'ho raddrizzato: visto in diagonale, la punta della freccia sporge dalla pancia verso il mirino. Da giudicare.
  Giudizio: **"l'arco è ancora orizzontale rispetto al corpo... Non è naturale. L'arco deve essere con la corda verso
  dietro e il legno in avanti"** (supera l'arco di piatto alla Minecraft). Fatto: dritto come lo tiene un arciere, corda
  verso gli occhi e legno in avanti, appena girato per vederne la curva e con la cima inclinata verso l'interno; teso si
  inclina di più e la freccia sta a sinistra dell'arco (sulla corda finiva dietro il flettente e non si vedeva). Visto a
  riposo e teso. Da giudicare.
  Giudizio (con screenshot): la freccia "ha qualcosa che non va" (la punta usciva da metà flettente). Gli ho proposto
  tre strade (freccia corta quasi invisibile, arco teso più in alto, la mano vera del modello); ha scelto una sua idea:
  **"inclinare l'arco verso l'alto di un 10 gradi e lasciare la freccia come è"**. Fatto da teso (cima verso gli occhi,
  attorno all'impugnatura): ora si vede più asta che sale dal basso accanto al legno. Visto teso.
  Giudizio: **"mi piace molto"** (arco dritto, corda verso gli occhi, inclinazione di 10° da teso approvati). Poi:
  **"l'arco deve essere nella mano sinistra e non nella destra... specchiare perfettamente tutto, dato che era
  perfetto"**. Fatto: tutto specchiato sul lato sinistro dello schermo, freccia sul lato dell'arco verso il centro.
  Visto a riposo e teso (a riposo la cima passa dietro la colonna degli attrezzi). Da giudicare.
  Giudizio: **"è tutto corretto ma... Era meglio a destra ma a questo punto dovremmo specchiare l'animazione quando non
  si è in prima persona"**; piano approvato ("si puoi procedere"). Fatto: in prima persona l'arco torna a destra; in terza
  persona l'arco sta nella mano destra (posizione di prima specchiata) e tendere, mirare e scoccare sono le animazioni del
  pacchetto specchiate esattamente (lo scheletro del personaggio è simmetrico), la sinistra tira la corda. Supera il "torniamo
  all'arco a sinistra" del 21 ottobre. Visto a riposo da dietro e teso di lato. Da giudicare.
  Poi: **nello zoom col destro "voglio vedere anche la mano"** e uscendo tornare alla vista di prima (fra le due proposte:
  l'arco della prima persona, non la visuale sopra la spalla, che gli ho sconsigliato perché copre la mira). Fatto: nello
  zoom si vede l'arco come in prima persona, sotto la vignettatura e la sfocatura del mirino; il ritorno alla vista scelta
  c'era già. Visto a riposo e teso. Da giudicare.
  Giudizio: **"ottimo lavoro"** (arco nello zoom approvato). Poi: **la spada in prima persona mostra il manico e non nasconde
  che manca la mano**. Fatto come per l'arco: più grande (1,15 invece di 0,8) e più bassa, la guardia sotto il bordo dello
  schermo, sale solo la lama. Visto a riposo; fendenti e parata non visti. Da giudicare.
  Giudizio: **"bene ottimo"** (spada approvata). Poi: **"Non riesco mai a trovare uno scheletro. Aumentiamo la probabilità
  che questi si palesino del 50%"**. Fatto: di notte gruppi una volta e mezza più frequenti (uno ogni 40-100 s invece di
  60-150, il primo entro 6-40 s); tetto invariato (7, 5 entro 50 m). Da giudicare.
  Poi: **distanza "di poco" più vicina, fra 40 e 110 m** (era 50-120) e, portando il tempo indietro con R, **a notte fatta
  non vedeva scheletri per minuti: "va resa un po' più dinamica"**. Fatto (numeri miei): il primo gruppo arriva 2-6 s dopo
  il calar della notte (anche con R; prima 6-40 s), e quando nessuno è entro 110 m l'attesa del gruppo seguente corre tre
  volte più in fretta; tetto invariato. Simulato: fermo, 11 gruppi a notte; correndo i sentieri, 14 incontrati (erano 6).
  Non visto in gioco. Da giudicare.
  Poi, prova sua: **un'"extra forza" oltre la tensione piena, che arrivi a raddoppiare la gittata**. Fatto (numeri miei):
  continuando a tenere premuto dopo la tensione piena, in 1,5 s la barra si riempie una seconda volta in azzurro
  (pulsa quando è piena) e la freccia parte fino a 66 m/s invece di 42: gittata massima circa 165 m invece di 81
  (simulata); danno e spinta come il tiro pieno. Vista la barra in uno screenshot; il tiro lungo non visto in gioco. Da giudicare.
  Poi: **piccone da fermo in terza persona inclinato un po' più in alto**, perché in un dislivello toccava terra. Fatto:
  da fermo il piccone ruota di 0,35 rad attorno alla mano e la testa sale (la punta bassa ora sta a metà stinco: vista in
  uno screenshot di fronte); il braccio resta com'era. Da giudicare.
  Giudizio: **"ottimo, funziona"** (piccone approvato). Poi (con screenshot): **a riposo la corda dell'arco attraversa il braccio**:
  angolarlo quanto basta per farla passare da una parte o dall'altra. Fatto: a riposo l'arco ruota di 0,7 rad sul suo asse
  lungo e la corda passa all'esterno del braccio e della mano (vista da dietro; a 0,5 rasentava ancora il polsino). Da giudicare.
  Giudizio: a 0,7 **correndo l'arco entra in faccia**: meno rollio e **beccheggio in avanti di qualche grado**. Fatto: rollio
  0,55 rad (a 0,45 la corda tornava sul braccio), punta davanti inclinata di 18° invece di 25°; vista da dietro a destra la
  corda passa all'esterno del braccio. Corsa non vista. Da giudicare.
  Poi: **ancora più in avanti, QUASI orizzontale**. Fatto: punta inclinata di 5°; visto da dietro a destra, corda sempre
  all'esterno del braccio. Corsa non vista. Da giudicare.
  Poi: **passando da piccone ad ascia o da spada a piccone il personaggio fa una piccola rotazione**. Causa: il gesto di
  riporre l'attrezzo finisce un fotogramma dopo il cambio, e in quel fotogramma con piccone, ascia o arco veniva preso per
  un colpo, che gira il personaggio verso la visuale o l'albero vicino. Corretto; non visto in gioco (serve cambiare attrezzo). Da giudicare.
  Poi: **in prima persona, guardando in basso, non si deve vedere che mancano i piedi**. Fra le mie due proposte (mostrare
  gambe e piedi del modello, o limitare lo sguardo in basso) ha scelto **limitare lo sguardo**. Fatto: in prima persona il bordo
  basso dello schermo non arriva sotto i piedi (circa 36° sotto l'orizzonte, di più nello zoom dell'arco); entrando con lo
  sguardo più in basso la visuale risale morbida. Visto in uno screenshot. Da giudicare.
  Poi: **ai conigli quello che è stato fatto per il maialino** (freccia conficcata nei punti stabiliti, fuga lontana
  imbizzarrita, freccia che segue il corpo, raccolta passandoci vicino) e **via le galline dal mondo per ora, codice
  lasciato** (sono i pulcini: il pollo kraft era già spento). Fatto: stesso codice per i due (il corpo del coniglio è
  lo stesso cubo del maialino, misurato); pulcini spenti con `WorldScene.ChicksOn`. Solo nelle verifiche, non visto in gioco. Da giudicare.
  Poi, **interfaccia** (discussa prima del codice): la colonna dei riquadri non è un inventario. Deciso: **la fila degli
  attrezzi sparisce** (compare 1,6 s quando si cambia attrezzo o lanterna, poi scivola fuori a sinistra), **frecce
  rimaste vicino al mirino**; **sacca col TAB** per i collezionabili (mele, blocchi quando torneranno, drop di scheletri e
  animali cacciati): **le mele si raccolgono passandoci sopra**, dalla sacca si mettono nello **slot "in mano"** come
  pila e **si mangiano col sinistro**; la mano si ricarica solo finché la pila in mano ha altre mele (alla Minecraft).
  Fatta la prima parte (vista in uno screenshot); la sacca è il passo successivo.
  Giudizio: **"non mi piace il numero sul mirino"** (non riproporlo); **gli attrezzi sempre visibili in alto** (fila in
  alto a sinistra coi 4 attrezzi e la lanterna, riquadro su quello in uso; supera la fila che sparisce), **la mela della
  salute a destra come prima**, **a sinistra la colonna degli oggetti, sempre visibile** (per ora solo le 10 frecce),
  **passando su una mela finisce lì e la si mangia selezionandola (in mano) col sinistro**; selezione con la rotellina,
  dopo gli attrezzi (sue risposte). Il TAB per ora non serve. Fatto: tasto E tolto (scelta mia: la raccolta lo
  sostituisce); la mela in mano si vede nella mano destra. Visto il HUD in uno screenshot; raccolta e mangiare solo nelle
  verifiche. Da giudicare.
  Giudizio: **"non mi piace ancora la gestione del menu"**. Nuovo disegno suo (supera i due precedenti): **attrezzi a sinistra
  come prima, nell'ordine spada, arco, accetta, piccone** (tasti 1-4), **staccata la lanterna**; **in basso 4 caselle in
  orizzontale per gli oggetti raccolti, all'inizio 10 frecce e 5 mele**; **TAB apre una finestra con 20 posti vuoti, gioco in
  pausa**, si spostano gli oggetti fra le caselle in basso e la sacca **col mouse, che compare solo lì, con un cursore in
  stile del gioco** (non quello del sistema). Fatto: cursore a freccetta di pixel; un clic prende, posa, unisce o scambia; la
  rotellina dopo gli attrezzi passa alle caselle piene in basso (scelta mia, come deciso prima per le mele); l'arco usa le
  frecce ovunque siano (come Minecraft, scelta mia). Vista la sacca aperta in uno screenshot (`ALONE_BAG=1`). Da giudicare.
  Poi, alla mia domanda se la colonna degli attrezzi fosse ridondante: **"mi convince"** la **barra unica in basso** come in
  Minecraft (attrezzi, stacco, 4 caselle degli oggetti, la lanterna in una casella più piccola in fondo: scelta mia), con
  **quadrati più piccoli e più in basso** e **la terza persona che mostri meglio il personaggio, senza che la barra lo
  copra**. Fatto: caselle 21 invece di 26, a 4 px dal bordo; telecamera più indietro (2,8 invece di 2,2 per lo zoom), con
  la stessa distanza minima e massima di Ctrl + rotellina. Visto in uno screenshot: il personaggio intero sopra la barra. Da giudicare.
  Poi: **elementi della barra "troppo piccoli e si vedono male"**, **lanterna grande quanto gli altri**. Fatto: caselle 25 (erano 21), lanterna 25 (era 15). Visto in uno screenshot. Da giudicare.
  Poi: **una freccia che cade vicino a un animaletto senza colpirlo deve farlo reagire: un salto indietro e uno sguardo
  curioso alla freccia; in un gruppo non tutti uguali, "altrimenti sembra finto"**. Fatto (numeri miei), per maialini e
  conigli: ognuno col suo ritardo e a modo suo (i vicini per lo più saltano indietro e la fissano, i più lontani si girano
  a guardarla, qualcuno non ci bada, qualcuno trotta via di qualche metro e si volta); mai tutti allo stesso modo; al più
  uno per gruppo, a volte, si avvicina piano e la annusa. Solo nelle verifiche, non visto in gioco. Da giudicare.
  Poi: **riquadri ancora più grandi** (non si vedeva l'interno né gli oggetti che ruotano); **le frecce non sono oggetti da tenere in
  mano: fuori dalle caselle e dalla sacca, solo un numero nella casella dell'arco**; **attrezzi divisi più nettamente dagli oggetti,
  più grandi e a sinistra, gli oggetti un po' più piccoli**; **a ogni partita la visuale torna quella normale** (lo zoom non si
  ricorda più). Fatto: attrezzi 36, oggetti e lanterna 29 (lanterna con gli oggetti: scelta mia), stacco largo fra i due gruppi;
  numero delle frecce in basso a destra nella casella dell'arco (rosso a zero); lo zoom del mirino dell'arco resta ricordato
  durante la sessione (scelta mia). Non visto in gioco: stava giocando. Da giudicare.
  Poi: **a mezzogiorno sentieri e neve accecanti: scurirli leggermente per la leggibilità**. Fatto: bianco della neve circa 20% più
  scuro (vale per terreno, erba, alberi e oggetti innevati), sentiero 15% più scuro. Visto in screenshot prima/dopo a mezzogiorno. Da giudicare.
  Poi: **"delle vere e proprie montagne che rendano il paesaggio più naturale. In cima alle montagne più alte deve essere innevato"**.
  Fatto (numeri miei): catene montuose su circa il 23% della terra, in ogni bioma (dal mare emergono come isole montuose),
  cime fino a circa 295 m, morbide nello stile del mondo, roccia viola sulle pendici più ripide; neve sopra circa 150 m con
  bordo irregolare, non sulle pareti ripide; niente laghi fra le montagne. La cima innevata più vicina è a circa 1,25 km dalla
  partenza (al limite della distanza visibile del terreno, 1300 m). Prima versione scartata da me: colline erbose con un velo
  bianco. Corretto anche un vecchio gradino fino a 2,5 m sulle coste delle isole. Visto in uno screenshot da 700 m. Da giudicare.
  Poi: **"sulla neve lasciamo delle impronte per un po'. Sia noi che gli animali"**. Fatto (numeri miei): stivali del
  personaggio, zoccoli dei maialini, zampe dei conigli, alternate destra e sinistra a ogni passo, solo dove si vede neve
  (terre innevate, neve caduta, cime); restano 90 s, svanendo negli ultimi 30; azzurro d'ombra sulla neve. Vista in uno
  screenshot una traccia di prova (`ALONE_PRINTS=1`): si leggono, l'erba innevata ne copre una parte. Scheletri esclusi
  (non chiesti). Camminata vera non vista in gioco. Da giudicare.
  Poi: **"quando la neve finisce e c'è il sole, il colore a terra è così chiaro che non si distingue nulla"**. Causa: durante la
  nevicata la luce è velata (fino al 36%), nella pausa torna piena. Fatto: al sole pieno senza nevicata la neve è più scura (fino
  al 62% del suo colore), quanto il velo toglieva; di notte e mentre nevica resta com'era. Visto prima/dopo con `ALONE_SKY=clear`:
  ora si leggono rilievi, erba e ombre; il tono resta un po' caldo (luce ambrata del giorno). Da giudicare.
  Poi, sulle impronte: **quelle del personaggio "non sembrano conseguenza dei miei passi, sembra un pattern che mi si disegna
  sotto"** (verificato: nascevano a distanza percorsa, al centro del corpo, non dai piedi); **orme tonde per tutti**; **orme anche
  per gli scheletri**. Fatto: personaggio e scheletri lasciano l'orma dove si posa davvero il piede del modello (quando
  l'appoggio passa all'altro piede, mai da fermi); maialini e conigli restano a passo (i loro modelli non hanno ossa leggibili),
  tutte tonde. Visto in uno screenshot: orme degli scheletri in fiamme che corrono sulla neve. La camminata del personaggio non
  vista in gioco (usa lo stesso codice). Da giudicare.
  25 ottobre 2026 (con uno screenshot): **quella è la visuale di default all'avvio** (uno scatto di Ctrl + rotellina più
  lontano: telecamera 3,16 indietro e 1,69 su; stessa distanza minima e massima). **Nella sacca prendere gli oggetti col mouse
  deve essere un drag and drop** (premi, trascina, rilascia; fuori dai posti torna al suo posto). **Farfalle di giorno di
  meno** (7 invece di 15), **del tutto assenti se piove o nevica**, e **non devono mai nascere né sparire davanti agli occhi:
  sempre e solo fuori dalla visuale**. Fatto; visuale vista in uno screenshot, il resto nelle verifiche. Da giudicare.
  Poi: **l'oggetto trascinato non deve spostarsi rispetto al mouse**: resta nel punto in cui l'ho preso. **Inventario in mano
  uniforme, "nessuna distinzione tra un'accetta o una mela"**: anche l'arco, con le sue frecce, si sposta o va in sacca come
  tutto il resto; **numerate tutte le caselline**. Fatto: 8 caselle uguali in basso numerate 1-8 (all'inizio spada, arco,
  ascia, piccone, mele), poi la lanterna (F); tasti 1-8 per le caselle, quindi **i tasti di prova stella, pioggia, neve, volo
  passano a F5-F8** (scelta mia); gli attrezzi non si impilano (si scambiano); il numero delle frecce sta sull'arco ovunque
  sia. Visto in uno screenshot (sacca aperta, mele trascinate). Da giudicare.
  Poi: **"se alcune icone non sono assolutamente ben visibili ingrandiamo tutto"**. Fatto: caselle della barra 36 (erano 31),
  della sacca 30 (erano 26), modellini più grandi nelle caselle; l'arco (disteso col lato lungo verso l'occhio, quasi
  invisibile) ora è dritto di piatto e dondola invece di girare. Visto in screenshot. Da giudicare.
  Poi: **nella sacca un oggetto conservato deve essere perfettamente di profilo, intero e riconoscibile al volo**
  (la spada girando si vedeva di taglio), **e anche durante il trascinamento** come starebbe nella sacca. Fatto: nella sacca
  e trascinati gli oggetti sono fermi, di profilo pieno, in diagonale con la testa in alto a destra (come le icone di
  Minecraft: scelta mia); nella barra continuano a girare (non chiesto di cambiarla). Visto in uno screenshot. Da giudicare.
  Poi: **ferme e di profilo anche le icone della barra** (fatto, anche la lanterna); **con la mela in mano il braccio si
  piega** (sembrava l'idle con la mela attaccata alla mano: ora braccio avanti e gomito piegato, mela sollevata al fianco);
  **gesto di riporre/prendere anche fra mano libera e mela**, come fra gli attrezzi (fatto; mangiata l'ultima la mano si
  svuota senza gesto: scelta mia). Visto da dietro in uno screenshot (`ALONE_APPLE=1`); il gesto non visto. Da giudicare.
  26 ottobre 2026: **correndo la mela deve muoversi col braccio** (la posa presa dall'idle teneva il braccio fermo) e **non
  era nella posizione giusta rispetto alla mano**. Fatto: braccio alzato e gomito piegato sopra l'animazione, che continua
  a oscillare; la mela sopra il pugno (centrata nella presa lo copriva del tutto). Visto da dietro, fermo; la corsa non vista. Da giudicare.
  29 ottobre 2026: studio sulla torre come modello per **varianti sparse nella mappa a basso costo**. Piano approvato
  (passi 1, 2, 3): **modelli salvati più variazioni dal seme**, **una torre ogni pochi minuti di cammino**, **stesso stile
  del Bastione per ora** (si varierà con le abitazioni). Passo 1 fatto: torre costruita da un progetto (`TowerPlan`:
  altezze dei piani, specchiata, ballatoio, balcone, tettoia, muri diroccati, pilastro, rovina, arredo, seme delle
  irregolarità); la torre approvata è il modello "Bastione", verificata identica al millimetro.
  Passo 2 fatto: quattro modelli salvati (Bastione; Vedetta, più alta sopra; Rudere, senza ballatoio, crollato e vuoto;
  Presidio, con balcone e tettoia) e variazioni dal seme (altezze, specchiata, parti presenti o no, rovina, pietre proprie).
  Visti in fila in screenshot (`ALONE_TOWERS=1` e `=2`). Da giudicare.
  Passo 3 fatto: torri sparse nel mondo (quadrati di 800 m, 70%, solo accanto ai sentieri, mai entro 220 m dalla
  partenza): in media una ogni 650-680 m, un paio di minuti di corsa; terreno, erba, alberi e sassi le conoscono dal seme;
  modelli costruiti in sottofondo solo vicino (dettaglio entro 90 m); armadi salvati per torre. Vista in gioco la prima
  (Bastione a -553, -436). Prestazioni non misurate. Da giudicare.
  30 ottobre 2026: trovate altre 2 torri, **"tutte e 3 identiche"** e due **senza mobili, quadri, tappeti, armadi**
  (era il modello Rudere, fatto vuoto da me: errore). Regole: **le torri devono essere diverse tra loro** e **contenere
  sempre almeno gli arredi base, anche disposti diversamente**. Fatto: larghezza propria (2,9-3,9 m di mezza larghezza),
  toni propri di pietra e legno, tetto a piramide d'ardesia su alcune (sempre sulla Vedetta stretta, mai sui ruderi),
  arredo sempre completo e disposto in modi diversi (tavolo in tre posti, letto con la testa avanti o indietro, tappeto e
  quadri variabili). La torre approvata resta identica. Visti in screenshot i modelli in fila e la stanza della Vedetta. Da giudicare.
  Poi: **"devo poter tenere la lanterna anche quando ho l'arco in mano"**. Fatto: la lanterna resta nella sinistra; tendendo
  segue la mano che tira la corda (braccio non alzato, per non rompere la posa). Visto in screenshot a riposo e teso. Da giudicare.
  Poi: **"cambiamo paradigma"**: **colonna verticale a sinistra di 5 posti**, **spada, arco, ascia e piccone fuori dalla sacca,
  sempre nei posti 1-4, scambiabili fra loro trascinandoli**; **il 5 è la mano libera o un oggetto preso dalla sacca**;
  **lanterna F come ultimo riquadro**. Supera la barra di 8 caselle in basso. Fatto (scelte mie): all'inizio la mano è libera e
  le 5 mele stanno nella sacca; le mele raccolte vanno con quelle in mano, se ci sono, altrimenti nella sacca (mai da sole nella
  mano libera); tasti 1-5, rotellina sui cinque posti; colonna centrata in altezza. Vista in screenshot (colonna e sacca aperta). Da giudicare.
  Poi: **attrezzi anche nella sacca, volendo**; **pile fino a 100** (erano 64); **destro su un posto: prende metà**;
  **destro su un posto mentre si trascina una pila: ne lascia uno**; **gettare gli oggetti trascinandoli fuori dalla sacca**.
  Fatto (scelte mie): i posti 1-4 restano solo per attrezzi; un attrezzo può stare anche nel posto 5; **gli attrezzi non si
  gettano** (tornano al loro posto); gli oggetti gettati spariscono (non cadono a terra: proposta da fare); la pila presa
  col destro si trascina tenendo premuto il destro, "ne lascia uno" vale mentre si trascina col sinistro. Solo nelle
  verifiche, non provato col mouse in gioco. Da giudicare.
  Poi: **gli oggetti gettati cadono a terra davanti, abbastanza lontani da non rientrare al volo** e **niente drag and drop:
  un clic seleziona l'oggetto, un altro clic lo posa** (supera il drag and drop chiesto stamattina). Fatto (numeri e scelte
  mie): cadono a 2,4 m davanti ai piedi (si raccolgono entro 0,9 m), con un arco di mezzo secondo, fermi dove toccano terra;
  si riprendono passandoci sopra dopo 0,6 s a terra; restano nel salvataggio; volano quando si chiude la sacca (il gioco è
  in pausa). Clic sinistro prende tutto, destro metà; con un oggetto preso il sinistro lo posa, il destro ne lascia uno, il
  sinistro fuori da sacca e colonna lo getta. Gli attrezzi ancora non si gettano. Solo nelle verifiche: il gioco non è
  partito (Windows ha bloccato `Alone.dll`, "criterio di controllo dell'applicazione"). Da giudicare.
  Causa: Smart App Control di Windows attivo (blocca i file non firmati senza reputazione); gli ho indicato come
  disattivarlo, decisione sua. Poi: **anche i posti 1-4 accettano mele e altri collezionabili, e gli attrezzi vanno in
  qualunque posto**; **aprendo la sacca il gioco non va in pausa**. Fatto (scelte mie): a nuova partita gli attrezzi
  stanno ancora in 1-4 e il 5 è la mano libera; le cose raccolte si uniscono a una pila uguale ovunque, altrimenti
  vanno nella sacca, mai in un posto vuoto della colonna (potrebbe essere la mano tenuta libera); con la sacca aperta
  il mondo va avanti ma il personaggio resta fermo; morendo la sacca si chiude. Solo nelle verifiche. Da giudicare.
  Poi: **anche il tasto E apre la sacca** (TAB resta) e **sullo schermo si chiama BORSA**. Fatto; README aggiornato.
  Poi: **le salite ripide rallentano, le discese accelerano**; **salendo sui monti niente palme (alberi con la chioma al
  loro posto), conigli invece dei maiali, fiori vivaci solo dove fa caldo, margherite in montagna**: **regola generale per
  tutto il mondo procedurale**. Fatto (numeri miei): il calore cala di 0,002 al metro oltre 30 m sopra l'acqua (le pianure
  restano identiche a prima); palme, tulipani, lupini e campanelle lasciano il posto da circa 75 m sopra l'acqua nelle terre
  miti (150 m nel deserto) e spariscono del tutto circa 35 m più su; anche il bosco segue la quota (il monte di un deserto ha
  boschi miti sui fianchi, pini in cima); maiali e pulcini restano in basso, conigli fino alle cime. Pendenza: su un fianco
  ripido (0,57) circa metà velocità in salita, +38% in discesa, fino a ×0,35 e ×1,4. Solo nelle verifiche. Da giudicare.
  Poi: **neve troppo grigia: più chiara senza abbagliare**; **ancora palme vicino alle montagne: non ce ne devono essere**;
  **non trova coniglietti tra le montagne**. Fatto: bianco della neve 0,80 (era 0,72), in pieno sole perde il 36% (era 38%;
  provato 28%: a mezzogiorno una crema che nascondeva i pendii); palme, fiori vivaci e maiali spariscono in tutte le catene
  montuose a qualunque quota (dove i rilievi diventano monti), non solo in alto; conigli anche nelle terre innevate e quasi in
  ogni quadrato tra i monti (95% invece di 60%). Conseguenza detta all'utente: la vita delle terre calde cede su metà della terra
  (monti circa 30%, terre innevate il resto). Visti in screenshot: neve a mezzogiorno, tre conigli tra i monti, alberi con la
  chioma e margherite ai piedi di un monte. Da giudicare.
  Poi: **finita una mela, se nella pila ce ne sono altre, il gesto di prendere la successiva** ("se no sembra strano").
  Fatto: la mano resta vuota un attimo e il gesto del cambio porta avanti la mela nuova. Non visto in gioco. Da giudicare.
  Poi: **nella borsa, posando un oggetto preso su un altro, il secondo resta preso sul cursore** (come Minecraft), non va
  dove stava il primo. Fatto; anche quanto non entra in una pila resta preso (scelta mia). Solo nelle verifiche. Da giudicare.


- Il 10 ottobre 2026 l'utente ha chiesto un branch `Kenney` come base del prototipo del gattino:
  rimossa la generazione delle rovine e la loro integrazione nel mondo. Le classi generiche per
  strutture restano disponibili ma inattive. Il primo prototipo usa `animal-cat.glb` del pacchetto
  Kenney Cube Pets (CC0), con idle, camminata e corsa, visuale in terza persona e corpo ridotto.
  Il suo stile arrotondato e cubico è provvisorio: l'obiettivo resta un gattino dai movimenti morbidi.
  La raccolta da distruzione di blocchi, alberi ed erba e i materiali da costruzione non appartengono
  più al gioco del gattino: si raccolgono frutti da terra, l'inventario conserva solo cibo e i gradini
  di mezzo metro si superano con un saltello automatico.

- Sempre il 10 ottobre 2026, sul pacchetto Kenney Cube Pets (24 animali con le stesse otto clip): l'utente ha
  detto "ottimo" ai saltelli ad arco in salita e in discesa, ha chiesto la clip del mangiare, i gesti sì/no
  del gattino al posto di testi a schermo e i maialini "come piccoli branchi procedurali". Maialini e gesti
  non sono ancora stati giudicati in gioco. Ha chiesto anche un parere sui protagonisti umani del pacchetto
  Kenney Mini Characters (12 omini squadrati con scheletro deformabile, 32 animazioni): ha deciso
  "restiamo sul gattino". Non riproporre protagonisti umani senza che lo chieda.

- Decisione dell'utente del 10 ottobre 2026: **niente più inventario**. Le mele si mangiano da terra con il
  tasto sinistro "che preme la mela, come per raccoglierla": il gattino la consuma a morsi finché sparisce.
  La mela non finita torna intera e non dà vita; alla morte non esistono più i meccanismi di prima (niente
  da lasciare a terra). Sostituisce quanto scritto sotto su inventario, tasto destro e metà dei materiali.
  I primi maialini non si trovavano (piccoli, nell'erba alta): ora stanno sui prati bassi e sono più grandi.

- L'accampamento abbandonato del 10 ottobre 2026 (modelli Kenney Mini Dungeon: vasi da rovesciare col naso,
  chiave portata in bocca fino a un cancello, baule) è stato **rifiutato ed eliminato** lo stesso giorno: "le
  misure sembrano sproporzionate", "è totalmente statico, non c'è interazione, nemmeno posso entrare nelle
  strutture", "così è totalmente inutile". Il codice è nella storia (commit `a3b2c4a`). Non riproporre quel
  pacchetto né costruzioni a moduli; se si ritenta un luogo, deve essere a misura di gattino, ci si deve
  poter entrare e deve reagire in modo evidente.
- Sempre il 10 ottobre: il salto "a piedi tutti dritti" è stato segnalato due volte. La prima correzione
  riguardava solo il saltello automatico sui gradini e non ha cambiato ciò che vedeva; la seconda dà una posa
  anche al salto con Spazio e alle cadute (da giudicare).

- Il 10 ottobre 2026 l'utente ha chiesto "un altro quadrupede più iconico" come protagonista e ha scelto la
  volpe del pacchetto Quaternius Ultimate Animated Animals (CC0, scheletro vero), da provare nel branch `FOX`
  (creato da `Kenney`). **Non ancora giudicata.** I maialini Kenney restano per ora, ma lo stile è diverso:
  se la volpe piace, andranno sostituiti con animali dello stesso pacchetto (lupo, cervo, husky, shiba...).

- Giudizi del 10 ottobre 2026 sui protagonisti provati: la volpe Quaternius **non è piaciuta affatto**
  ("vuole essere realistico ma non lo è abbastanza. Meglio qualcosa di meno realistico. Non per forza
  animali"); i mostri di Quaternius "non mi piacciono proprio"; Cube World gli sembra il migliore "perché ha
  moltissimi personaggi utilizzabili"; il robottino RobotExpressive è secondo "ma è isolato". Criterio suo:
  **tanti personaggi nello stesso stile**. Ha poi chiesto di provare KayKit Adventurers ("sono umani ok... ma
  vale la pena di provarci"), quindi il vecchio no ai protagonisti umani non vale più. Fatto nel branch
  `KayKit` col viandante incappucciato: **"mi piace molto"** (10 ottobre 2026). Ha chiesto fra quali
  personaggi può scegliere; non ha voluto sceglierne uno da riga di comando: "dammi nel menu la possibilità di cambiare
  personaggio" (fatto: Settings, voce Personaggio). Le scelte del giocatore vanno nel menu, non in variabili.

- 10 ottobre 2026: **"i maialini restano"**, e più avanti il mondo si potrà popolare con altri animali dello
  stesso pacchetto Kenney Cube Pets ("ma lo facciamo dopo": non farlo senza richiesta). L'utente guarda le
  foto ufficiali dei pacchetti e nota le differenze (la benda dell'incappucciato mancava perché avevo preso
  la versione 1.0 da GitHub): scaricare sempre l'ultima versione dalla pagina dell'autore.

- Richieste dell'utente del 10 ottobre 2026 sul viandante KayKit (cambiano decisioni precedenti dello stesso
  giorno): il personaggio parte **con la spada in mano**, la **rotellina** la toglie e sceglie fra le armi
  "che posso trovare in seguito" (torna quindi un elenco a schermo, breve, dopo la rotellina); la mela **si
  prende in mano e si mangia con l'animazione** (non più col muso da terra); due viste, **terza persona e
  prima persona** "in cui si vede solo la mano o la spada" (tasto V e menu). Fatto, non ancora giudicato.
  A cosa serva la spada (combattere? cosa?) non è stato deciso: chiedere prima di aggiungere attacchi o nemici.

- Comandi chiesti dall'utente l'11 ottobre 2026 (viandante KayKit): la **rotellina** passa fra spada, piccone
  e mani nude (verso del giro invertito su sua richiesta: rotellina in su = il successivo); **Ctrl + rotellina** avvicina e allontana la visuale in terza persona (la distanza minima di
  circa 1 m era "troppo vicina": ora circa 1,4 m); il tasto **E** interagisce con gli oggetti (prende la mela);
  il **tasto sinistro** agita la spada "a mo' di colpire" o dà colpi col piccone; **a mani nude si corre
  sensibilmente più veloce**. Il piccone (KayKit RPG Tools Bits) è posseduto dall'inizio "per ora". I colpi sono
  solo un gesto: cosa colpiscano (nemici? rocce?) non è stato deciso, chiedere prima. Fatto, non ancora giudicato.
  Poi, lo stesso giorno: tenere premuto il tasto sinistro continua a menare fendenti o picconare; "i
  picconamenti sugli alberi o sui pinnacoli devono distruggere i blocchi come accadeva prima" e "ripristiniamo
  quindi anche il menu laterale con i blocchi". Torna quindi (cambia la decisione del 10 ottobre "niente più
  inventario"): il piccone abbatte alberi e rompe blocchi, i cubetti si raccolgono, la colonna di caselle a
  sinistra li mostra. Non richiesti e quindi non rimessi: posare blocchi, strappare erba e canne, semi. La spada
  resta un gesto. Fatto, non ancora giudicato.
  Sempre l'11 ottobre, dopo aver provato: **via la prima persona e via la scelta del personaggio** ("elimina la
  possibilità"): resta solo il viandante incappucciato visto da dietro; non riproporle. Ha chiesto più varietà
  nei fendenti: quattro colpi di spada a rotazione. La prima versione non l'ha soddisfatto ("il secondo è troppo
  lento e di tipo simile al primo"): ora diagonale, affondo, orizzontale, dall'alto, più rapidi (0,45-0,6 s), da giudicare.
  Il cambio istantaneo fra piccone e spada non gli piaceva: "vorrei si facesse in modo da far capire che lo si
  mette in saccoccia". Fra tre proposte ha scelto il gesto del braccio dietro la schiena ("facciamo la 2 e
  proviamo"); scartate per ora la semplice sparizione verso il fianco e gli attrezzi visibili sulla schiena.
  Fatto, da giudicare.
  Per vedere il personaggio di profilo mentre corre aveva pensato a Shift; fra le proposte ha scelto "tasto
  destro e ritorno": tenendo il tasto destro il mouse gira la visuale attorno al personaggio senza cambiare la
  direzione di marcia, rilasciandolo la telecamera torna dietro. Fatto, da giudicare.
  "Penso che il personaggio sia davvero troppo basso": provato a 1,7 m e subito tolto ("riporta il personaggio
  alla dimensione precedente, era perfetto"): **l'altezza di 1,25 m è approvata, non cambiarla**. Ha chiesto
  anche che il personaggio **corra sempre, alla velocità massima** (via il doppio W), e di controllare il nuoto:
  a riposo restava tutto sott'acqua, ora galleggia con testa e spalle fuori (da giudicare).
  Ha chiesto di vedere di più spada e piccone da dietro (braccio aperto di lato) e di togliere il mantello al
  viandante (fatto: resta il cappuccio). Da giudicare.
  Poi: **le azioni sugli oggetti (mangiare la mela) col tasto destro**, non più con E (un clic breve; tenuto
  resta la visuale libera). E sui gradini in fila il personaggio "sembra continuare a saltare": su sua proposta
  niente più saltello, la corsa prosegue e personaggio e telecamera salgono in modo morbido (il saltello del
  gattino, a suo tempo approvato, resta nel codice ma spento). **I gradini così "vanno a meraviglia"**
  (approvato); il clic destro per la mela invece no ("test fallito"): **si interagisce col tasto E**, il destro
  è solo la visuale libera. Ha chiesto una posa di salto (i piedi restavano uniti), e in acqua **la testa sempre
  fuori** e una nuotata "in stile rana almeno con le braccine": fatte (niente immersione; bracciate costruite
  in codice), da giudicare. Poi ha chiesto che il nuotatore **segua il moto ondoso "come le ninfee"**, che
  muova "le gambine" e stia col corpo più in avanti: fatto (gambe a rana, busto inclinato), da giudicare.
  Erba al passaggio: l'ha voluta più spostata e che torni su "con un po' di ritardo lasciando un piccolo
  sentiero per un po'"; fiori e canne si spostano anche loro "ma tornano su subito". Fatto, da giudicare.
  La prima versione **non andava**: erba e fiori si spostavano "preventivamente" (raggio troppo largo) e il
  movimento dei fiori era "innaturale" (tutto il ciuffo inclinato dalla base). Regola: **lo spostamento avviene
  mentre si passa, non prima**: solo ciò che il corpo tocca. Rifatto così, da giudicare.
  Anche la seconda versione non andava: i fiori "si deformano invece di spostarsi"; ha suggerito "ulteriori
  giunti", anche per le canne. Terza versione: ogni stelo ha il suo piede e si piega intero, col fiore rigido
  in cima. Da giudicare.
  Dal suo screenshot (lupini): "non ci sono giunti e lo stelo rigido piegato non si lega più bene ai fiori";
  e dopo il passaggio i fiori devono avere "una certa inerzia a risalire, un po' come l'erba". Quarta versione:
  steli tagliati in più pezzi che si incurvano, risalita ritardata (circa un secondo e mezzo). Da giudicare.
  Quarta versione: canne quasi bene "se non fosse per la parte del fiore che si sposta", fiori "non vanno
  affatto bene". **Ultimo tentativo concesso**: "se non va evitiamo che si spostino. Sarebbe però un vero
  peccato". Quinta versione: ogni stelo ruota attorno al piede (non si allunga) e fiore o spiga gli restano
  attaccati rigidi. Se non lo approva, togliere lo spostamento di fiori e canne (resta quello dell'erba).
  Giudizio: "le canne vanno meglio" (tenerle così); i fiori invece devono richiudersi **senza inerzia** ma
  **ondeggiando un po'**, "se no sembra strano". Fatto, da giudicare.
  **"Ottimo adesso"**: erba, canne e fiori al passaggio sono approvati così, non ritoccarli.
  Poi, sul piccone: aiutare la mira verso l'albero vicino, una barra che mostra quanto manca ad abbatterlo,
  alberi più grossi che durano di più e danno più blocchi. Fatto, da giudicare (la barra qui l'ha chiesta
  lui: il vecchio "niente barre" riguardava la salute del giocatore).
  Precisazione sua (avevo capito il contrario): l'aiuto alla mira vicino a un albero "deve essere alto", e
  **mentre si piccona, girare il mouse non interrompe**: il personaggio continua a colpire l'albero e la
  visuale girata "fa vedere solo il profilo". Fatto così.
  Scatto (11 ottobre 2026, sua richiesta): doppio W aumenta la velocità, con una **barra di scatto** che,
  esaurita, fa tornare alla corsa normale; risale da sola lentamente e **mangiando torna subito al massimo**.
  Fatto, da giudicare (durata 6 s, ricarica 30 s, velocità ×1,45: numeri miei).
  A ×1,45 "non apprezzo differenza": portato a ×1,9. E regola sua: **arrivata a zero la barra, niente scatto
  finché non è tornata al massimo**.
  Poi ha cambiato idea: scatto un po' più lento (×1,6), **"per ora" sempre disponibile, senza barra** (il
  fiato resta nel codice di `Vitals`, non usato). Sul salto: va bene la gamba avanti, ma **a ogni salto
  successivo la gamba avanti deve essere l'altra** "e tutto il resto di conseguenza". Fatto, da giudicare.
  "Non riesco più a vedere il cielo e le galassie": guardando in alto da dietro il personaggio la visuale ora
  sale verso il cielo. La trasparenza del personaggio, chiesta da lui, l'ha poi fatta togliere ("non serve"):
  **il personaggio resta sempre opaco**.
  Regola sua sulla telecamera: **deve essere immune ai cambi di livello del terreno** (guardando in alto
  saltava sugli scalini): ora segue la superficie liscia del terreno, non i gradini.
  E la salita verso il cielo era troppo sensibile ("troppo facilmente a guardare le stelle quando voglio solo
  guardare il gioco o l'orizzonte"): ora oltre una certa inclinazione la visuale sale uno a uno col mouse.
  ("Ottimo": la visuale verso il cielo così è approvata.)

- 12 ottobre 2026: ha chiesto l'elenco degli altri animali del pacchetto Kenney Cube Pets per **sostituire i
  polli con animali "a tema"** (quindi il gallo kraft, fin qui il suo preferito, è destinato a uscire: non
  ancora deciso con cosa). Intanto ha voluto **mucche a gruppi che vagano come i maiali, più grosse**, e
  **"per prova" qualche giraffa**. Fatto, da giudicare; i polli sono ancora al loro posto.
  Viste, le ha fatte togliere subito: **via mucche e giraffe, dentro i conigli**; e **via il pollo kraft
  ("eventualmente lo rimettiamo": il codice resta, torna con `ALONE_KRAFT=1`), al suo posto covate di
  pulcini**. Non riproporre mucche e giraffe. Conigli e pulcini fatti, da giudicare.

- 12 ottobre 2026, cambio degli attrezzi: la rotellina "non cambia puntualmente", "come se ce ne volessero
  molti [scatti]", cambio "pasticciato" (sommavo le frazioni: il suo mouse manda 0,1 a scatto). Ora **ogni
  scatto è un cambio**, e su sua richiesta **i tasti 1, 2, 3 scelgono direttamente** (spada, piccone, mani
  nude: ordine mio, mostrato nell'elenco coi numeri); **pioggia e neve sono sui tasti 4 e 5** (la stella
  cadente di prova sul 6). Da giudicare.

- 12 ottobre 2026: "quando mi avvicino a un gradino in salita il personaggio si compenetra per un po' nel
  gradino prima di salire". Ora ciò che si vede comincia a salire poco prima del gradino (una rampa di circa
  un decimo di secondo di corsa) ed è in cima quando il corpo ne tocca la faccia. **"È ottimo"**: approvato.
  Poi: **"non devo poter picconare se non c'è un albero o qualcosa di picconabile"**: il piccone si muove
  solo se il colpo cadrebbe su un albero o un blocco (la spada resta un gesto a vuoto). Da giudicare.
  Sul salto: tenendo Spazio "sembra quasi una corsa" (la falcata in aria si ripeteva senza toccare terra).
  Regole sue: **da fermo si salta a piedi uniti**; correndo, il salto tenuto vuole "un passetto in mezzo".
  Fatto (0,22 s a terra fra un salto e l'altro, numero mio; un nuovo colpo di Spazio salta subito). Da giudicare.
  Giudizio: "ancora innaturale". Sua proposta, che **sostituisce l'alternanza delle gambe a ogni salto**: il
  salto parte **col piede destro avanti**, all'atterraggio **due passetti piccoli**, e riparte ancora col destro
  avanti. Fatto (0,36 s a terra, numero mio). Da giudicare.
  Giudizio: "quasi". Poi: **tre passetti e si cambia gamba** (torna quindi l'alternanza; il primo salto col
  destro). Fatto (0,5 s a terra, numero mio). **"Ottimo adesso"**: il salto così è approvato, non ritoccarlo.
  Poi: **finendo in acqua il personaggio passa a mani nude**. Fatto: in acqua non si può impugnare nulla e
  uscendo resta a mani nude (scelta mia, non chiesta: non riprende l'attrezzo da solo). Da giudicare.

- 13 ottobre 2026: ha chiesto se nei pacchetti ci fossero asce come attrezzo e poi "introduci Ascia e
  lanterna". Fatto con `axe` e `lantern` di KayKit RPG Tools Bits (lo stesso del piccone), posseduti
  dall'inizio: tasti e rotellina ora sono spada, piccone, ascia, lanterna, mani nude (1-5); **pioggia e neve
  passano ai tasti 6 e 7** (stella cadente sull'8). Scelte mie, non sue, da giudicare: **l'ascia abbatte gli
  alberi e il piccone rompe solo i blocchi** (gliel'avevo proposto come esempio, ha risposto solo "sì");
  la lanterna pende dalla mano davanti al petto e fa una luce calda di circa 12 m, sempre accesa quando è
  in mano. Cosa si faccia con la lanterna oltre alla luce non è stato deciso.
  Lo stesso giorno: "la lanterna mentre corro sembra compenetrarsi nel terreno", da sistemare "tenendo la
  mano che la tiene leggermente più alta anche durante la corsa". Fatto (braccio alzato dalla spalla, anche
  da fermo: la base della lanterna resta sopra il terreno per tutta la falcata). Da giudicare.
  Poi, sempre il 13 ottobre (cambia le scelte mie scritte sopra su ascia e piccone, e la spada non è più
  solo un gesto): **le mele a terra più piccole e sempre vicino ad alberi da chioma** (via quelle sparse nei
  prati; "la mela in mano non cambia"); **un albero si può rompere anche col piccone o con la spada, ma col
  doppio del tempo**; **i blocchi: il piccone è il più veloce, "le altre modalità triplicano il tempo"**;
  **barra di avanzamento anche sui blocchi** e **un mirino che nasce sui blocchi per scegliere quale
  aggredire**. Fatto, da giudicare. Scelte mie: per "altre modalità" ho inteso ascia e spada (mani nude e
  lanterna non rompono nulla); l'arbusto non conta come albero da chioma; le mele sono a 0,3 (erano 0,5);
  il mirino è una crocetta sul punto del blocco dove cadrebbe il colpo, e compare solo con un blocco a tiro.
  Conseguenza: vicino alla partenza non ci sono più mele (il primo albero che ne porta è oltre i 70 m).
  Giudizio sul mirino a crocetta: "il sistema di picconamento non è fluido. Serve qualcosa di più diretto";
  **al posto del mirino, evidenziare la faccia del blocco che si sta per picconare** (fatto: faccia velata
  di chiaro con bordo luminoso; la crocetta è tolta; da giudicare). Ha anche chiesto se sia il caso di passare
  da soli alla prima persona dopo un po' di colpi (l'aveva fatta togliere l'11 ottobre, ora la ripropone
  lui per il picconamento). Gli ho proposto, e ha accettato ("proviamo la prima persona come hai detto tu"):
  **solo per i blocchi**, dal primo colpo che cade su un blocco la telecamera scivola agli occhi in mezzo
  secondo e torna dietro circa un secondo dopo l'ultimo colpo; si vede solo l'attrezzo in mano. Fatto, da
  giudicare. Resta valido che la prima persona come vista a scelta (tasto V, menu) non va riproposta.
  Giudizio: "continua a essere macchinoso. La posizione del piccone sembra strana. **Devi copiare il modo
  usato da Minecraft in prima persona**". Rifatto così: la visuale va agli occhi appena si tiene premuto su
  un blocco (girandosi verso il punto mirato da dietro), l'attrezzo sta e oscilla coi numeri di Minecraft
  (basso a destra, colpi rapidi di 0,3 s tenendo premuto), crocetta piccola al centro dello schermo; restano
  la faccia illuminata e la barra; il tempo per rompere un blocco non cambia. Da giudicare. Regola che ne
  ricavo (mia): per tutto ciò che riguarda rompere i blocchi il riferimento è Minecraft, da copiare alla
  lettera prima di inventare varianti.
  Giudizio finale della giornata: **"non mi convince la prima persona né il modo di evidenziare i blocchi da
  rompere"** (via tutte e due, anche la versione Minecraft: non riproporre la prima persona né la faccia
  illuminata, e la regola qui sopra su Minecraft non vale più). Fra tre proposte ha scelto la **telecamera
  sopra la spalla** (con un attrezzo in mano e un blocco a tiro la telecamera va di lato e il blocco al centro
  dello schermo è quello colpito) e, per segnarlo, il **blocco appena più chiaro** (scartati per ora: scelta
  automatica del blocco davanti, cursore a scatti, contorno sottile, solo le crepe). Fatto, da giudicare.
  Giudizio: **"non va bene, è scomodissimo trovare il blocco da aggredire!"**. Senza cambiare sistema ho
  aggiunto (scelte mie): la mira aiutata verso il blocco più vicino al centro dello schermo (c'è quasi sempre
  un blocco scelto), un puntino al centro, il blocco scelto molto più chiaro (0,8 invece di 0,45). **Non
  visto in gioco** (stava giocando lui: mai lanciare il gioco mentre `Alone.exe` è aperto, la compilazione
  normale fallisce perché il file è occupato; compilare e verificare in una cartella a parte con
  `dotnet build tests/Alone.Checks -o <cartella> -p:UseAppHost=false`). Da giudicare. È il quarto tentativo
  sul modo di scegliere il blocco: se non va, proporre la scelta automatica del blocco davanti, senza mira.

- 14 ottobre 2026: "il sistema di rottura dei blocchi è davvero poco intuitivo e quasi inutilizzabile", dentro
  un pinnacolo scavato "non riesco a selezionare cosa picconare"; ha chiesto idee "anche stravolgendo il metodo"
  e un pinnacolo di prova vicino alla partenza (fatto: `ALONE_TEST_SPIRE=0` lo toglie). Fra le idee ha scelto
  **"A + C"**: **niente mira**, il colpo cade sul blocco accanto al personaggio nella direzione in cui guarda,
  e l'altezza della visuale sceglie la fila (sotto i piedi, ai piedi, alla testa, sopra la testa), come in
  Dragon Quest Builders; **in un pinnacolo scavato la telecamera passa attraverso la roccia**, i blocchi fra
  telecamera e personaggio spariscono e, con l'occhio nella roccia, tutto è scuro tranne una finestra rotonda
  sul personaggio. Via la telecamera sopra la spalla e il puntino. Scartate per ora: lo scavo camminando (la
  "trivella", da aggiungere solo se blocco per blocco è lento) e il colpo ad area. Da giudicare.
  Provato: **"non funziona"**, "spacco i primi blocchi poi non seleziona", "mi serve ESTREMA semplicità per lo
  scavo". Causa: la fila dipendeva dall'altezza della visuale, e guardando il personaggio dall'alto i colpi
  andavano sotto i piedi. Ora si scava sempre davanti, all'altezza del corpo, il blocco più vicino e più basso
  per primo: tenere premuto e camminare apre una galleria. Sotto i piedi o sopra la testa solo guardando quasi
  in verticale. Regola: **lo scavo deve essere estremamente semplice**, niente che dipenda dalla mira fine. Da giudicare.
  Giudizio: **"molto meglio"** (lo scavo davanti all'altezza del corpo va bene). Invece **le mura del pinnacolo
  che diventano trasparenti entrando "troppo innaturale"**: tolte (taglio e finestra scura); la telecamera torna
  a fermarsi contro la roccia. Non riproporre muri trasparenti o tagliati.
  Poi, sempre il 14 ottobre, idee sue approvate in blocco: **ogni colpo davanti rompe i due blocchi** all'altezza
  del corpo (un varco alto quanto il personaggio; pozzi in verticale a un blocco), **spigoli chiari** dei blocchi
  che verranno rotti (al posto del blocco schiarito), **più detriti e polvere a ogni colpo**, e **il pavimento**:
  dove si scava si posa da sola una lastra sottile (scelte da lui: **lastre lisce squadrate nel viola della
  roccia**), che si rompe con un paio di colpi lasciando il terreno normale e non restituisce nulla. Fatto, da
  giudicare. Prossimi passi concordati, uno alla volta: **2) inventario unico**: in cima alla colonna di sinistra
  le caselle fisse degli attrezzi (spada, piccone, ascia: tasti 1-3), sotto i materiali; la rotellina scorre
  tutto; **la lanterna non è più nella rotellina: il tasto F la prende nella mano sinistra** (si può avere lanterna
  più spada, ascia, piccone o blocco); i tasti di prova diventano **4 stella cadente, 5 pioggia, 6 neve, 7 volo**
  (il volo era su F). **3) posa dei blocchi** dall'inventario col tasto sinistro, senza mira (davanti al
  personaggio), mostrando **gli spigoli chiari del posto dove andrà** (la vecchia regola "niente anteprima del
  blocco da piazzare" è superata). Rompere un blocco posato sul terreno lascia il pavimento anche fuori dai pinnacoli.
  Giudizio sullo scavo a due blocchi: "quasi". Richiesta sua: **al coperto la visuale passa da sola in prima
  persona, "come minecraft"**, e fuori **torna in terza persona in pochi secondi** (fatto: 0,5 s per entrare,
  2,5 s dopo l'ultimo momento al coperto per uscire; attrezzo in basso a destra disegnato sopra le pareti, colpi
  rapidi; nessuna crocetta perché non si mira). La prima persona come vista a scelta resta esclusa. Da giudicare.
  Giudizio: **"molto meglio"**. Poi: uscendo si torna in terza persona **alla stessa velocità con cui si entra**
  (fatto), e **via gli spigoli illuminati: al loro posto una crocetta che indica dove si colpisce** (fatto: al
  centro della faccia colpita, in prima e in terza persona). Da giudicare.
  Poi: blocchi "con le texture che vibrano" nello scavo (causa probabile, non vista in movimento: le facce del
  terreno nascosto sotto il pinnacolo sullo stesso piano della roccia; ora la roccia sta 4 mm più in fuori);
  **la crocetta deve seguire perfettamente la vista e permettere di colpire il pavimento davanti** (fatto: in
  prima persona si colpisce esattamente il blocco sotto la crocetta, al centro dello schermo; sulle pareti
  restano i due blocchi insieme, il pavimento da solo); **il piccone in prima persona era troppo alto** (più
  basso, si vede meno manico). In terza persona resta lo scavo davanti senza mira. Da giudicare.
  Poi: **anche in terza persona, con il piccone, il "+" deve muoversi con lo sguardo** (fatto: con un attrezzo
  in mano la visuale guarda un po' oltre e sopra il personaggio, che scende sotto il centro, e si colpisce il
  blocco sotto il "+"; tolta così anche in terza persona la scelta senza mira). Da giudicare.
  Poi: **il "+" non deve mai cadere sul personaggio, deve sempre essere la proiezione di ciò che si punta**
  (fatto: il centro dello schermo resta sempre sopra la testa; "+" tenue quando nulla è a portata), e **di nuovo
  un solo blocco per colpo** ("vista la facilità attuale a rompere i blocchi"). Da giudicare.
  Poi: **blocchi rotti al doppio della velocità** (pietra col piccone in un colpo), **ascia e lanterna più alte in
  prima persona**, e **Ctrl + rotellina oltre lo zoom minimo porta in prima persona** (indietro con la rotellina
  torna dietro): qui la prima persona a scelta la chiede lui, vale solo così (niente tasto V né menu). Da giudicare.
  Poi: **i pinnacoli nascono su terreno perfettamente piano, senza scalini** (fatto: terreno spianato sotto e
  attorno, raccordo morbido); in prima persona **campo visivo più largo** (85° invece di 70° non si notava: "non mi pare di aver visto le modifiche al fov"; ora 95°). Poi: "entrando nel rifugio... percepisco che divento più basso": gli occhi in prima
  persona ora sono a 1,5 m invece di 1,02; **il gioco parte alle 10 del mattino**; nel pinnacolo di prova c'è già
  **una stanza scavata e pavimentata con un corridoio** verso la partenza (solo in un mondo nuovo). Il campo visivo largo
  rimpiccioliva e spostava attrezzi, braccio e lanterna ("come se il fov... adesso spaccasse tutto"): ora ciò che si
  tiene in mano ha una proiezione sua a 70°, come in Minecraft; braccio ridotto (1,15); poi lanterna più grande in prima persona, del braccio solo la mano (braccio
  girato verso l'occhio), campo visivo a 85° su sua richiesta; lanterna il 10% più piccola e verso l'angolo (se ne vede circa metà); in
  prima persona **il cambio d'attrezzo è un'uscita in basso del vecchio e un'entrata del nuovo**, non più il gesto
  che sembrava un colpo. Giudizio: **"la lanterna in prima persona è perfetta adesso. Il piccone
  anche"** (approvati, non ritoccarli); ascia un po' più alta, spada più piccola con la punta in vista; in terza
  persona l'inquadratura non cambia più prendendo la lanterna (era uno scatto non voluto). Segnalato e non ancora
  capito: in terza persona il piccone "si muove in maniera innaturale" rispetto all'ascia (che va "perfettamente").
  Poi precisato: postura e movimento non belli come l'ascia, e tenuto "da troppo in basso": ora il piccone si porta
  al fianco e colpisce come l'ascia, impugnato più in alto; in prima persona un po' più basso; della spada in prima
  persona si vede la lama con la punta, l'elsa (senza mano) fuori schermo. Giudizio: **il movimento del piccone in
  terza persona ora è "perfetto"**. Poi: spada più grande con l'elsa ben sotto; da fermo il braccio col piccone un
  po' alzato (la punta finiva sotto terra); girandosi, ciò che si tiene in prima persona resta indietro dal lato
  opposto (faceva il contrario). Da giudicare. Poi: lanterna che ondeggia mentre ci si sposta (fatto, a pendolo coi passi). **Passo 2 fatto** (15
  ottobre 2026): una colonna sola a sinistra (attrezzi 1-3 in cima, caselle dei materiali sotto, lanterna con F in
  fondo), la rotellina scorre attrezzi, caselle piene e mano vuota; un materiale in mano si vede (cubetto); la
  lanterna nella mano sinistra insieme all'attrezzo, anche in prima persona; tasti 4 stella, 5 pioggia, 6 neve,
  7 volo. Da giudicare. Poi: in terza persona lanterna e piccone un poco più alti (quasi
  sfioravano terra); in prima persona lanterna e piccone molto più bassi, se ne vede il minimo, in continuità con la
  terza persona; spada più grande. Poi: "non ci siamo... continuità tra terza persona e prima": in prima
  persona la spada ora pende verso l'esterno come in terza, l'ascia verso l'esterno e in basso (interpretazione
  mia, da giudicare). Poi: punta della spada più in avanti e un po' a destra; l'uscita dal rifugio
  verso la terza persona è un'animazione più lenta (1,2 s) e non più uno scatto. Ascia in prima persona: "ok". Lo scatto all'uscita restava: il corpo
  ricompariva di colpo a metà scivolata; ora ricompare appena la telecamera esce dalla testa (scivolata di 1,4 s,
  vista in una sequenza di fotogrammi). Spada spostata più a destra con la stessa inclinazione. Resta il passo 3: posare i blocchi (spigoli chiari del posto dove andrà), **attrezzi che
  ondeggiano** con i passi, il respiro e le girate, e **la mano sulla lanterna** (fatta a cubetti, guanto e
  manica, come il braccio di Minecraft: scelta mia). L'utente: "perché per la mano non hai usato la mano già
  esistente nel modello?": ora la lanterna la tiene **il braccio vero del personaggio**. Regola: usare i pezzi dei
  modelli esistenti prima di costruirne di finti. Giudizio: "veramente brutta, troppo sottile e troppo
  visibile lo stacco": ora più grossa e più lunga (moncone fuori schermo). Non vista: stava giocando. Da giudicare.
- 15 ottobre 2026: "c'è qualcosa che non mi convince e forse adesso cambiamo un po' tutto". Branch di prova
  **`TestPersona`** (da `KayKit`, commit `d1bff4a`): "smontiamo un po' di cose fatte e se ci va le riprendiamo dal
  commit". Prima scelta: **la prima persona si attiva da sola solo col piccone in mano** (via riparo, cavità e
  sguardo in basso). Poi: **"i pinnacoli e i blocchi da rompere non esistono più. Il mondo non è più a gradini ma
  con declivi morbidi"**, "rendendo tutto compatibile con le nuove scelte". Fatto: terreno continuo, via pinnacoli,
  pietra luminosa dei fondali, vene, scavo e lastre; la luce dei fondali ora segue le curve di livello. Scelte mie,
  da giudicare: il piccone resta (abbatte alberi, più lento dell'ascia) e il codice generico dei blocchi resta
  dormiente. Non ancora visto dall'utente.
  Poi, sempre il 15 ottobre: "entrare in acqua fa cambiare visuale per un istante, e anche uscire... deve essere
  una esperienza smooth" (fatto: stessa inquadratura dentro e fuori dall'acqua); **immersione: Shift scende verso il
  fondale, Spazio torna in superficie** (scelta mia: senza tasti, sott'acqua si resta sospesi; vicino alla superficie
  si galleggia); **le canne nascono solo sulla riva asciutta**; **via la prima persona automatica col piccone**
  (resta solo Ctrl + rotellina); **via tutto l'inventario dei blocchi** (conseguenza mia: gli alberi abbattuti non
  danno più nulla, niente cubetti) e **i tre riquadri degli attrezzi in basso al centro** (tolto anche il riquadro
  della lanterna: F la prende ancora). Da giudicare.
  Subito dopo: **riquadri degli attrezzi di nuovo a sinistra, col riquadro della lanterna accanto**, e gli
  attrezzi nei riquadri **tridimensionali che ruotano lentamente** (fatto). Poi: "crea un primo esempio di
  sentiero... vicino allo spawn point. Devo capire se mi piace un'idea che ho in mente": fatto un sentiero di terra
  battuta che parte 4 m davanti alla partenza e serpeggia per circa 260 m fino al bosco (larghezza, colore e
  sassolini scelti da me). Da giudicare: chiedergli qual è l'idea prima di estenderlo.
  Giudizio: **"non mi piace il sentiero... i sassolini sono palesemente finti"** (via i sassolini dipinti, non
  riproporli). Fra le sue due strade (texture realistica, oppure cespugli ai lati e sassi 3D da pacchetti liberi) ha
  scelto, fra tre mie proposte, il **KayKit Forest Nature Pack** (CC0): cespugli tondi tinti d'oliva col colore del
  prato e sassi tondi grigio-lilla ai lati; tolti i cespugli a cubi del pacchetto (scelta mia). Da giudicare.
  Giudizio: **"fai un sentiero serio... senza erba nuova che non ho mai chiesto. Mi ero limitato a chiedere qualche
  sasso e una texture realistica"**; i sassi "sembra esistano solo nel sentiero", **cespugli non richiesti** (via:
  non aggiungere cose non chieste), la texture "sembra cioccolata". Rifatto: foto vera di un sentiero sassoso
  (Poly Haven "Rocky Trail", CC0) e sassi sparsi a gruppetti in tutto il mondo, pochi anche ai bordi del sentiero.
  Ho inteso "erba nuova" come i cespugli verdi. Da giudicare.
  Giudizio: la foto **"non mi piace affatto"** (non riproporla): **il sentiero usa la texture del terreno che c'è
  in tutto il mondo, più scura**; accanto al sentiero **ciuffi d'erba piccoli e addensati e alcuni belli alti, non solo
  ai bordi, a volte più spessi**. Fatto (scurimento 0,55, fascia fino a circa 3 m, 15% di ciuffi alti: numeri miei). Da giudicare.
  Poi: **più largo, ma dal confine attuale al nuovo deve solo sfumare verso il resto del terreno**. Fatto: il centro
  resta com'era, oltre il vecchio bordo 1,2 m (numero mio) in cui terreno scuro ed erba bassa sfumano nel prato. Da giudicare.
  Poi: **in lontananza il sentiero deve un po' dissolversi**, **sfumatura più larga** e **qualche ciuffo evidente per
  segnarlo**. Fatto: oltre i 35 m lo scuro cala a macchie fino a 140 m, sfumatura di 1,8 m, ogni 7 m circa (70% dei
  posti) un ciuffo alto e folto (1,2-1,8 m) su un lato o sull'altro; numeri miei. Da giudicare.
  Giudizio: **"hai solo aggiunto regressioni"**: voleva il sentiero **più largo** (non solo la sfumatura), **meno
  evidente in lontananza** e più sfumato all'esterno; "in lontananza somiglia ad un'ombra nera e questo non va bene";
  "i ciuffi d'erba e i sassi a fare da cornice al sentiero sono inesistenti". Regola: **se una richiesta non è chiara,
  fare domande**. Rifatto: larghezza 2,4 m (era 1,6), scuro caldo color terra invece che grigio, in lontananza quasi
  sparisce (da 12 a 70 m), sfumatura di 2,5 m, ciuffi di cornice sempre a piena altezza sull'erba accorciata della
  sfumatura, sassi più grandi e fitti proprio sul bordo. Da giudicare.
  Visto io dallo screenshot: l'erba accorciata su tutta la sfumatura sembrava un prato rasato. Alle mie domande ha
  risposto: nella sfumatura **sfuma solo il colore del terreno, l'erba resta alta** fino al bordo; la cornice sono
  **gruppi di ciuffi ogni pochi metri, alternati ai sassi** (non una fascia continua). Fatto: un gruppo folto ogni 3,2 m
  circa (a volte con un ciuffo alto al centro) e fra un gruppo e l'altro da uno a tre sassi. Da giudicare.
  Giudizio (con suo screenshot): **"il sentiero è minuscolo. Deve essere almeno grosso il triplo"**, deve sfumare
  verso l'esterno e **nella sfumatura riempirsi di pietre e ciuffi più scuri** che diano l'idea del confine, che poi
  sfumano anch'essi; "se ti viene complesso fare un sentiero scuro fallo chiaro, l'importante è che sia **visibile e
  ben tramato**". Fatto: largo circa 7 m, bordo di 3 m per lato dove il prato si dirada (non si accorcia) e compaiono
  sassi e ciuffi scuri sempre più radi, trama di fibre più marcata, in lontananza resta visibile. Da giudicare.
  Giudizio: **"è sfumato per niente, finisce improvviso come tutti gli altri. È enorme e non ci sono i ciuffi che ho
  chiesto"**; riferimento suo: **uno sterrato di Far Cry 5** (terra chiara polverosa larga 3-4 m, il prato che si
  riprende i bordi in modo irregolare, ciuffetti sulla terra). Rifatto su quel modello: terra chiara larga circa 3,5 m,
  bordo di circa 2,5 m (variabile a macchie) dove il prato torna a poco a poco (prima pochi ciuffi bassi, poi più fitti
  e alti), con ciuffetti addensati e qualcuno alto e sassolini sulla terra. Da giudicare.
  Il primo colore era "chiarissimo" (quasi bianco): scurito verso il sabbia della foto, con il suo via libera a un avvio di prova. Da giudicare.
  Poi: **"i ciuffi bassi al centro non mi piacciono"** (via i ciuffetti sulla terra e l'erba accorciata) e **ai lati
  ciuffi "enormi altissimi giganteschi", almeno fino al collo del personaggio**. Fatto: ciuffi folti di 1,1-1,9 m dove
  il prato torna, ai lati della terra. Da giudicare.
  Poi: **"elimina tutti i ciuffi di confine"**; **sentiero più stretto ma irregolare** (a volte più largo, a volte più
  stretto); **biforcazioni che si riuniscono**; **sul sentiero la stessa erba del resto del terreno, solo un po' più
  corta**. Fatto: larghezza fra circa 1,2 e 2,8 m, ogni 45 m circa un ramo che si stacca, si allontana 4-8 m e rientra
  dopo 20-38 m, erba del prato alta la metà al centro del sentiero; restano la terra sabbia sotto e i sassolini ai lati.
  Non visto in gioco (stava giocando). Da giudicare.
  Poi: **"elimina OGNI TRACCIA di fili d'erba nel sentiero"**; **usare la trama del resto del terreno con tracce scure
  e tracce più chiare di quel fieno**; **scurire il terreno e dargli il colore dell'erba attorno**. Fatto: niente erba
  sul sentiero, colore del prato attorno scurito, fibre di fieno in due strati molto marcate. Da giudicare.
  Giudizio: **"hai rimpicciolito la larghezza per l'ennesima volta"** e **niente colore scuro né "quel marrone"**: il
  colore "come prima" (chiaro) ma preso dal prato attorno. Alla mia domanda ha scelto **larghezza media di circa 5 m**
  (irregolare). Regola: **non cambiare la larghezza del sentiero senza che lo chieda**. Fatto: 5 m circa (3,3-6,7),
  rami più lontani, colore del prato attorno alla luminosità del sentiero sabbia. Da giudicare.
  Poi: **colore costante giallino, a volte verdino** come l'inizio del sentiero di prima, **non più preso dal
  terreno attorno**; **lungo tutto il bordo partono fili d'erba corti che allontanandosi diventano erba alta**.
  Fatto (fili al 12% dell'altezza sul bordo, prato pieno a circa 2,5 m: numeri miei). Da giudicare.
- 16 ottobre 2026: **"per il momento" niente macchie di erba turchese, rosa, viola o blu**: solo fieno e verde
  (`AccentColour` a 0, il codice resta). I fiori luminosi restano dove stavano le macchie (scelta mia, non chiesta).
  Poi verde al 60%, ma subito: "era meglio esattamente l'opposto": **fieno circa 60%, in varie sfumature (da tostato
  a dorato), verde circa 40%**. Fatto, da giudicare. E **sott'acqua il corpo del nuotatore sta orizzontale** (in
  superficie resta come approvato, testa fuori). Fatto, visto solo da dietro con la posa forzata, da giudicare.
- 16 ottobre 2026: ha chiesto modelli di casette Creative Commons per un villaggio nello stile del mondo. Fra le mie tre
  proposte (Quaternius Medieval Village MegaKit, KayKit Medieval Hexagon, Kenney Fantasy Town Kit) ha scelto
  **Quaternius** e una prova su una zona spianata vicino alla partenza. Fatto: una casetta 3×3 moduli in scala 0,75 (porta
  1,75 m per il personaggio di 1,25), colori pieni per triangolo presi dalle texture (scelta mia, per lo stile del mondo),
  porta aperta, terreno spianato a 14 m dalla partenza. Da giudicare.
  Giudizio: **"il modello mi è sembrato privo di carattere. Un giocattolo"**; ha chiesto **le collisioni ai muri** (fatte: si
  entra solo dalla porta, larga 0,8 m) e se sia complesso un villaggio nello stile della foto del pacchetto.
  Gli ho stimato circa una settimana (texture vere, case con carattere, villaggio, interni) e proposto prima una sola
  casa ricalcata sulla foto: **"sì"**. Fatta: texture vere del pacchetto (array sull'unità 15), casa a due piani a scala
  piena (pianterreno di pietra, piano a graticcio, ante aperte, balcone, tetto lungo con comignolo, cordolo). Da giudicare
  prima di proseguire con le altre case e il villaggio.
  Poi **"prova il villaggio"**: fatto, cinque case diverse (1-2 piani, pietra o intonaco, balconi) ai lati di una strada
  lastricata di 34 m, carri, casse, steccati, a 30 m dalla partenza. Da giudicare.
- 16 ottobre 2026: **nemici della notte, gli scheletri KayKit** (scelta sua; il vecchio no ai nemici dei camminatori non
  vale più per questi). Sue regole: **la spada li colpisce, servono 10 colpi; loro con 5 colpi mi azzerano; appaiono di notte
  vicino ai boschi; se mi vedono mi seguono finché uno dei due muore; a 50 m mi perdono e tornano al bosco d'origine; ne
  appaiono 2 o 3; per ora solo il sole li fa ritirare, correndo al centro dei boschi dove spariscono; tutti e quattro,
  assortiti**. Fatto (numeri miei: vista 20 m, corsa 4,5 m/s, un colpo ogni 1,7 s, un gruppo alla volta, il "bosco" è un posto
  con almeno 5 alberi in 14 m). Da giudicare.
  Poi: **"non vedo gli scheletri"** (di notte). Sorgevano a 60-90 m nel bosco più fitto e restavano lì al buio; alla mia domanda
  ha scelto **"così, ma visibili"**: occhi luminosi e una luce spettrale verdognola attorno a ciascuno; e ora sorgono solo
  quando gli alberi attorno sono costruiti. Poi mi ha dato **3 avvii di prova senza chiedere** ("da ora ne hai a disposizione 3"):
  usati tutti e tre; il gruppo sorge dove dice il registro (55-72 m, in un bosco più in basso) ma resta invisibile dietro
  l'erba alta e i tronchi anche con ossa luminose. Poi "altri 3" avvii: da vicino (ALONE_SKELETON=still) si vedono bene; ha
  scelto che **si aggirino ai margini dei boschi** (fatto: sorgono sul bordo verso di lui e ci camminano attorno). Dalla
  partenza il loro bosco è oltre il dosso che scende al lago: nascosto dal terreno, si vede solo avvicinandosi. Da giudicare.
  Poi: **"li ho visti"**. Richieste: **non devono ammassarsi** (fatto: 1,6 m fra loro), **velocità diverse** (fatto: 0,8-1,2
  ciascuno), **io devo colpirli più velocemente, con fendenti veloci di varia natura** (fatto: sei fendenti di 0,26-0,36 s,
  erano quattro di 0,45-0,6), **loro danno un po' di colpi e poi si fermano a riposare, schivando un po'** (fatto: raffiche di
  2-3 colpi, riposo 1,5-2,5 s di lato, schivano un terzo dei colpi mentre riposano), **altri devono sorgere nei boschi ogni
  volta che mi avvicino** (fatto: ogni bosco entro 70 m ha il suo gruppo, al massimo 9 scheletri; un bosco si ripopola un
  minuto dopo). Numeri miei. Da giudicare.
- **Approvati e da non toccare**: le campanelle luminose e i lupini.
- Margherite, tulipani e fiori stella stanno sotto il ginocchio (circa mezzo metro al massimo).
- I "fiori nati dalla luce" (iris, papaveri e gigli luminosi con steli chiari e semi di luce) sono
  stati tolti dalla mappa il 7 ottobre 2026 su richiesta dell'utente: i modelli restano nel codice
  ma non vanno piazzati. Restano campanelle, lupini, margherite, tulipani, fiori stella e loti.
- Semina e strappo dell'erba (`Blocks.Plant`, `TearUp`, `CanPlant`, `Planted`, e i campi di salvataggio `TornGrass` e `PlantedGrass`): l'utente li mantiene, il gioco li userà in futuro. Non rimuoverli come codice morto, anche se oggi nessun comando li chiama.
- Niente anteprima o evidenziazione del blocco da piazzare; niente suggerimenti a schermo.
- Il barattolo dei semi è cubico; in mano è grande e tagliato in basso (non si vede che manca la mano).
- L'intro: scritta ALONE bianca nel nero (stile del riferimento: maiuscole pesantissime e larghe)
  con alone rosa, barra di caricamento finta, poi a mondo pronto tutto lo schermo sfuma verso il
  mondo. Lettere che si svuotano, zoom attraverso la O, costruzione a blocchetti e spessore 3D sono
  stati provati e tolti.
- Spuma: poca dietro al nuotatore; sulla riva una risacca che va e viene, più fitta dove l'onda
  si infrange. Le texture di rumore fini sembrano un "reticolato": evitarle.
- Pioggia rara e spontanea, mai nella neve, rarissima nel deserto.
- Un solo mondo procedurale con cinque biomi graduali (Deserto, Prateria, Colline, Isole, Innevato).
- Isole volanti, cascate, onde frangenti, oggetti da raccogliere e cristalli giganti sono stati
  tolti (ottobre 2026): non vanno rimessi senza che l'utente lo chieda.
- Polli: la forma a blocchi precedente (gambe più lunghe, becco e bargiglio nel secondo colore
  di luce) è salvata nel tag git locale `polli-blocchi-v1`; dal 3 ottobre 2026 si prova la versione
  più grossa, con gambette corte, becco arancio e bargiglio rosso.
- Polli: la versione a blocchi "approvata" (gambette corte, zampe e becco arancio, bargiglio e
  cresta rossi, occhi neri, codina, testa quasi cubica) è nel tag locale `polli-blocchi-v2`. Accanto
  c'è il pollo origami (dalla foto di galline di carta dell'utente).
- **Il gallo origami di carta kraft (coda di lame arancio) è il modello preferito in assoluto
  dall'utente**: non stravolgerlo. Dal 3 ottobre 2026 ogni gruppetto è un gallo kraft con le sue
  galline kraft (stesso corpo, cresta bassa, codina corta); pollo a blocchi e gallina origami bianca
  sono esclusi dal gioco per ora (il codice resta: `ALONE_CHICKEN_STYLE`).
- Sole: alba alle 5, tramonto alle 19, arco simmetrico con il sole allo zenit a mezzogiorno. Giorno chiaro,
  terreno non abbagliante; mantenere il riscaldamento delicato della luce diurna (ambrata).
  Il cielo deve essere azzurro naturale e rilassante nelle ore centrali, mentre alba e tramonto
  conservano rosa, prugna, pesca e gli altri colori saturi precedenti. La prova con terreno ed erba
  arancioni è stata rifiutata. La richiesta successiva cambia la palette del prato:
  fieno predominante, verde come seconda tinta più comune, viola/rosa/blu/turchese
  soltanto in macchie casuali circoscritte. Erba e suolo condividono la palette.
  Usare fieno e verde oliva smorzati come negli screenshot del 6 ottobre (07:53 e 07:54),
  evitando giallo acceso e verde troppo saturo. Margherite e tulipani predominano sui prati
  fieno/verdi; i fiori luminescenti si concentrano sui prati viola, rosa, ciano e simili.
  Di notte mantenere la luce e il cielo intensi precedenti.
- Erba: ripristinata la distribuzione precedente delle altezze. La prova con erba corta
  predominante e prati alti rari è stata rifiutata; mantenere i prati ordinari, le zone corte
  dei polli e le zone di erba alta originali.
- Ombre: niente ombre dei singoli fili di erba, producono puntini che sfarfallano. Mantenerle
  per alberi, canne e steli più spessi.
- Polli: reagire alla vicinanza con un breve spostamento di pochi metri, poi tornare calmi;
  evitare fughe prolungate, svolte frequenti e dispersione esagerata. Nessuna pausa obbligata mentre
  vengono inseguiti: rallentare in base alla sicurezza, osservare chi si avvicina e reagire subito
  a una nuova minaccia. Tempi e reazioni individuali, senza arresti sincronizzati.
  Quando osservano il giocatore, mettersi di tre quarti o di fianco per guardarlo con un occhio;
  sguardi frontali solo raramente.
- Menu: mettere in pausa mondo, orologio e animazioni; in finestra liberare il puntatore per usare
  altre applicazioni. Dopo aver perso il focus, un clic sulla finestra riattiva i tasti del menu.
- Trama approvata e permanente: simile a fieno sulle piastrelle erbose, dello stesso colore
  del suolo. I segmenti corti bordati sono stati rifiutati perché sembravano batteri:
  usare fili lunghi chiari e scuri, fitti e sovrapposti, che coprano la piastrella lasciando
  leggibili le giunzioni. Tolti F8 e toggle nel menu Grafica. Anche il terreno senza erba
  deve avere la trama, più tenue e scura sulle rive per dare l’idea di umidità. Erba e
  piastrella sottostante devono condividere il colore, variando solo le sfumature.
- Sopravvivenza (tappa 1, fatta in forma minima il 6 ottobre 2026 con carta bianca: l'utente non
  l'ha ancora provata né approvata nei dettagli): una sola mela in alto a destra, il modello
  a cubetti del frutto che ruota come in inventario, con accanto la percentuale di salute, piccole come le icone e i numeri dell'inventario (scelta
  dell'utente del 6 ottobre 2026). Le dieci mele in fila, sia in rilievo frontale sia a cubetti di
  tre quarti, sono state rifiutate. Nessuna barra, cuoricino o valore separato di fame.
  La salute non cala col tempo né si rigenera da sola: diminuisce per danni e si ripristina
  mangiando frutti; in futuro potranno esserci erbe mediche e altre cure. L'utente ha rifiutato
  i vassoi negli angoli, le due file in basso troppo simili a Minecraft e la barra della salute.
  Frutti corallo sotto la chioma di un albero su tre. Richieste dell'utente del 7 ottobre 2026:
  devono ondeggiare con le fronde e stare attaccati alla chioma (non galleggiare accanto), si
  staccano uno a uno con un paio di colpi come un blocco (scuotere il tronco fa ancora cadere
  quelli rimasti), e mangiare ha un'animazione: mela davanti alla bocca, morsi, briciole che
  volano; alla fine la mela non rimpicciolisce ma si ingrandisce venendo verso la testa e sparisce dietro. Tasto destro per mangiare; morte con metà dei materiali a terra e risveglio alla partenza.
- Chiome degli alberi tonde: la prova a cubetti del 7 ottobre 2026 è stata tolta dal codice (il
  cambio di grana con la distanza era troppo netto); non riproporla.
- La mela resta a cubetti ("pixellosa"): la prova della mela tonda, anche rossa e lucida, è stata
  rifiutata il 7 ottobre 2026 ("molto meglio quelle di prima") e tolta dal codice.
- Creature della notte (tappa 2, piano approvato il 7 ottobre 2026): solo i blocchi di cristallo e
  glowstone le tengono lontane (non i fiori luminosi); il letto viene dopo; lampo, avviso a schermo
  e suoni sono fuori dalla prima versione. I fantasmi velati di luce non sono piaciuti ("ma bastano
  a provare le dinamiche"): l'utente ha voluto un essere concreto a blocchetti, come gli zombi di
  Minecraft, che si avvicina e non torna indietro dopo aver colpito. Non ancora visto in gioco.
  L'8 ottobre 2026 l'utente ha fatto togliere dal gioco anche i camminatori ("gli zombie"),
  lasciando il modello nel codice (tornano solo con `ALONE_WALKERS=1`): le notti sono di nuovo
  senza nemici finché non si decide la direzione del progetto. Non rimetterli senza richiesta.
- Direzione emersa dal brainstorming dell'8 ottobre 2026 (ancora da consolidare, l'utente era "nel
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
  Sempre l'8 ottobre l'utente ha chiesto: più tipi di blocco se il metro limita, diversi materiali,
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
- **Cambio di mentalità dell'8 ottobre 2026 (decisione dell'utente, dopo aver visto il villaggio a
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
  Giudizio dell'utente sulla prima rovina (8 ottobre, dopo averla vista di notte in gioco): "credo
  sia la direzione giusta". Ha chiesto altre costruzioni in zona, percorribili all'interno con
  scale, e di eliminare la compenetrazione fra pietra e terreno alla base (da un suo screenshot).
  Fatto: il terreno sotto le architetture ora viene spianato, e attorno al tempio c'è un recinto
  con porta e mura camminabili, viale di colonne, torre a quattro piani da salire fino al tetto,
  archivio con scalone e galleria. Da giudicare. Mancano ancora: vegetazione sulla pietra (c'è
  solo muschio dipinto), statue, rovine altrove nel mondo, storie e oggetti.
- Giorno e notte durano 15 minuti reali ciascuno (scelta dell'utente del 7 ottobre 2026; prima il
  ciclo intero era di 20 minuti).
- Le prestazioni contano: ogni effetto nuovo va misurato, e l'acqua è il punto delicato.

## Storia del progetto

- Il repository `yo-dem/Mine` su GitHub conserva tutta la storia e i rami precedenti
  (`first-version`, `terreno-realistico`, `alone`, `alone-build`, `alone-voxel`).
- Questo repository (`yo-dem/Alone`, privato) parte dallo stato del 2 ottobre 2026, rinominato.
- I salvataggi vecchi non contano più: il formato si può cambiare senza preoccuparsi di loro.
- 20 ottobre 2026, sentieri antichi: la rete che collega i punti di giunzione **non deve essere visibile**
  come reticolo: va bene che molti tratti sfumino prima del loro punto. Regole fissate dall'utente: nessun
  sentiero finisce nel nulla, né attraversa o finisce nell'acqua; l'unica fine ammessa è lo sfumare
  progressivo fino a confondersi col terreno (perdita graduale della distinguibilità); al massimo tre
  sentieri per crocevia, niente stelle; solo su erba o alberi; il sentiero iniziale si collega alla rete
  o sfuma, senza radura in fondo. Non riproporre l'instradamento su griglia come rimedio.
- 26 ottobre 2026: **una torre come quella della sua foto** (miniatura dipinta "The Bastion Tower"), "nella forma e nel
  colore", con **una porta che si apre col tasto destro avvicinandosi**; mi ha chiesto prima se fosse fattibile (risposta:
  sì, costruita col codice nello stile del mondo, non scolpita pietra per pietra; la torre del file a pagamento non si può
  usare). Sue scelte: **per ora solo il pian terreno percorribile**, **"emula bene quei colori"**. Fatto (scelte mie): a
  26-40 m dalla partenza, porta verso la partenza, terreno spianato; muratura di pietre irregolari grigio-azzurre, grigie,
  beige, ocra, rosate e lilla con il bordo alto chiaro, muschio a ciuffi; pietre d'angolo e conci chiari con fughe scure;
  fascia di legno, finestra acuta con sbarre, ballatoio su puntoni, parapetto rotto con pilastro e travi spezzate, balcone a
  destra, tettoia a sinistra, muro diroccato; dentro una stanza con acciottolato e soffitto di assi. Il destro apre o chiude
  la porta solo da vicino e guardandola (altrimenti resta visuale libera, parata, mirino); la porta non si salva (chiusa a
  ogni avvio). Mancano rispetto alla foto: il leone sullo stemma, gli alberi secchi, i ciuffi di fieno sui cornicioni.
  Visti in screenshot (prima versione specchiata e a mattoni scuri, corretta); la porta aperta vista; aprirla col mouse e
  l'interno solo nelle verifiche. Da giudicare.
  Poi: **glitch nelle pietre d'angolo** (due serie compenetrate per spigolo: corretto), **dentro bisogna essere quasi in prima
  persona** (fatto: nella stanza la visuale va da sola agli occhi, uscendo torna dietro, come la prima persona scelta) e **il
  tetto della tettoia si attraversava** (ora è solido). Visti in screenshot gli angoli e la stanza dagli occhi. Da giudicare.
  Correzione: **dentro "non proprio in prima persona ma quasi. Voglio ancora vedere il mio corpo"** (non riproporre la prima
  persona automatica nelle strutture) e **vicino a un muro, ruotando la visuale, niente glitch né attraversamenti del corpo o
  della struttura** (regola per ogni telecamera). Fatto (numeri miei): dentro la telecamera si avvicina a circa 1,8 m; ovunque
  si ferma prima dei muri e, se spinta a meno di 1,4 m dal corpo, sale sopra la testa guardando avanti; si allontana piano.
  Visto: con le spalle a mezzo metro dal muro non attraversa nulla ma si vede quasi solo il cappuccio. Da giudicare.
  Poi: **"l'interno delle costruzioni deve essere poco illuminato. Sembra che invece sia solo un ambiente in ombra. Soprattutto
  la notte"**. Fatto (numeri miei): nella stanza arriva un decimo della luce del cielo, di più vicino alla porta aperta; il
  sole entra solo dalla porta; la lanterna illumina in pieno anche di giorno. Visti di giorno (penombra, porta chiara) e di
  notte (quasi buio); con la lanterna in mano non visto. Da giudicare.
  Poi: **"bene, il buio funziona"**; ma **da vicino le texture "sono palesemente disegni e poi mancano di irregolarità"**:
  **angoli troppo perfetti, legno troppo levigato e senza parti più grosse o più strette, simmetria totale degli angoli che
  stona con una rovina**. Fatto (numeri miei): rilievo delle pietre, del legno e dei ciottoli che la luce segue; pietre d'angolo
  ognuna diversa, un po' storte, alcune cadute; dentro pietre sporgenti negli angoli e dai muri, basamento grezzo, assi del
  soffitto e travi di misure diverse; fascia, porta e tetto della tettoia in pezzi diversi; sassi caduti irregolari. Visti gli
  angoli esterni; il rilievo all'ombra si nota poco e i contorni delle pietre restano a scalini (texture a 128). Da giudicare.
  Poi: **"si procedi"** (risoluzione doppia e rilievo anche all'ombra) e **"elimina i detriti di legno all'interno, le uniche
  irregolarità devono essere pezzi di muretto a blocchi che danno texture al muro"** (non rimettere detriti sul pavimento).
  Fatto: tolti sassi e asse dal pavimento, sulle pareti interne toppe di muretto a blocchi sporgenti; immagini a 256; il rilievo
  si legge anche all'ombra. Misurato: nessuna differenza di FPS con e senza torre. Visti fuori (pietre bombate, contorni fini);
  dentro solo al buio. Assi e travi del soffitto restano (scelta mia). Da giudicare.
  Poi: **"ci sono troppi colori, sembra un po' un mosaico. La pietra deve dare sul grigio, con al limite il muschio nelle fughe"**
  e **"esistono spigoli vivi in ogni dove. Nulla deve essere perfettamente dritto mai. Nessuno spigolo, nessun angolo. nessuno
  scalino"** (regola per ogni architettura: non riproporre pietre colorate né spigoli vivi). Fatto: solo grigi, muschio solo
  nelle fughe; ogni blocco con gli spigoli arrotondati (non dove prosegue un altro blocco, così niente solchi), tutto suddiviso
  e piegato da un campo morbido; muri diroccati senza gradoni. Visti l'angolo e la torre intera; restano vivi i bordi delle
  aperture (porta, feritoie, finestra). Da giudicare.
  Poi: "La Torre" è memorizzata (tag git locale `la-torre`). L'utente vuole affiancarle "La Casa", "Il Mulino", "La Stalla" per
  un villaggio medievale; piano accettato: prima alleggerire la torre e fare la versione da lontano (**"vai coi punti 1 e 2"**),
  poi La Casa, il villaggio solo dopo. Fatto: torre vicina da 181 a 95 mila triangoli, da lontano 13 mila oltre i 40 m,
  stesso aspetto (visti vicino e a 36/46 m). Corretta alla cieca una fessura sottile fra tratti del muro diroccato. Da giudicare.
  27 ottobre 2026: **"vedo ancora quelle righe"** (fessure fra i tratti del muro diroccato), **10 avvii concessi per questa
  sessione**, **smussare tutti gli angoli a 90° e gli spigolini**, **poi passare alla Casa**. Fatto: muri diroccati e parapetto
  ognuno un pezzo unico dalla cima ondulata (niente fessure: viste sparire), bordi delle aperture smussati. **"La Casa"**
  (disegno mio, da giudicare): pianterreno di pietra grigia con pietre d'angolo, porta rettangolare sotto un architrave di legno
  (si apre col destro come quella della torre), finestrella con un'anta storta; primo piano a graticcio sporgente sul davanti,
  pannelli grigio calce, finestre con ante; tetto ripido di assi a corsi con un buco, timpani di assi, camino di pietra; dentro
  stanza buia con focolare. A 15-21 m dalla torre, alla sua stessa quota, porta verso la torre (nel mondo di prova a
  -756.8, -301.8). Viste in screenshot facciata, tre quarti e interno. Codice comune alle costruzioni (`Building`) per le prossime.
  Giudizio: **"non mi piace la casa né l'ultimo arrotondamento che ti ho fatto fare alla torre"**; con uno screenshot: **il muro
  diroccato "era naturalmente a muretto e ci stava"** (non rifarlo a cima ondulata), **"gli spigoli fastidiosi per me sono
  quelli verticali"**. Fatto: muri diroccati e parapetto di nuovo a blocchi; le righe tolte in altro modo (tagli dove finisce il
  blocco vicino, piegatura lenta in verticale), viste sparire. La casa resta in attesa di decisione (toglierla o rifarla).
  Poi: **"per la casa mantieni per ora questa, ma eventualmente fanne una più semplice"**, con un riferimento (casetta di pietra:
  muri di pietra squadrata grigia, porta ad arco con conci e anta di legno, tetto d'ardesia a lastre spesse con trave di colmo di
  legno, abbaino, camino, basamento di lastre, botte). Fatto **"La Casetta"** (la Casa resta): immagini nuove di pietra squadrata
  e ardesia; nel mondo di prova a -770.2, -309.8, porta verso la torre. Lui stava giocando: viste solo le immagini in PNG, la
  casetta poi vista in gioco (di tre quarti e da vicino: somiglia al riferimento; ardesia scurita perché al sole veniva chiara). Da giudicare.
  28 ottobre 2026: **"elimina entrambe le casette per il momento e concentriamoci sulla torre. Non eliminarne il codice"**
  (fatto: `WorldScene.HousesOn` spento, codice e verifiche restano) e **le frecce si conficcano nei muri della torre**. Fatto:
  si piantano dove incontrano i muri (come nei tronchi); corretto anche un difetto: una freccia che sfiorava un muro finiva
  in cima al muro. Una freccia piantata in alto resta irraggiungibile, come negli alberi. Solo nelle verifiche. Da giudicare.
  Poi: **"elimina tutti i log che vedo durante l'esecuzione se non ti servono"** (tolti i due della torre: posizione e triangoli;
  restano quelli chiesti con `ALONE_FPS_LOG` e gli errori del salvataggio) e **attorno a ogni costruzione procedurale terra più
  chiara/giallina, irregolare, come un sentiero, senza erba**. Fatto: piazzale col colore del sentiero a circa 9 m dalla torre
  (7-11 m a macchie, bordo sfrangiato), che sfuma nel prato in 2 m; niente erba, alberi né sassi; erba bassa al bordo che cresce.
  Visto dall'alto in uno screenshot. Da giudicare.
  Giudizio: **"la parte chiara potrebbe anche andare bene, ma dovrebbe essere più irregolare. Alcuni punti vicino alla costruzione
  altri un po' più lontana"** e **una seconda scia più interna e più scura, irregolare, che sfuma nella prima**. Fatto (numeri
  miei): bordo a lobi da circa 5 a 12,5 m dal centro della torre; dentro una terra più bruna e scura, a lobi suoi (circa 3-9 m),
  sempre almeno un metro dentro la chiara, che sfuma in 3 m. Visto dall'alto in uno screenshot. Da giudicare.
  Giudizio: **"la parte scura deve essere molto vicina ai muri e su tutto il perimetro. tutto"**. Fatto: piazzale e parte scura ora
  si misurano dai muri (prima dal centro, e in alcuni punti la parte scura finiva sotto la torre); terra bruna contro i muri tutto
  attorno, larga circa 1,3-3,2 m, irregolare, che sfuma nella chiara (a 2,6-7,8 m dai muri); colore più scuro di prima. Vista in uno
  screenshot dall'alto, sui lati verso la telecamera (gli altri li copre la torre), anche con la prova in rosso. Da giudicare.
  Poi: **"falla solo meno scura ed evidente"**. Fatto: la terra contro i muri toglie circa un terzo del colore chiaro (prima più
  della metà); forma e larghezza invariate. Non visto in gioco. Da giudicare.
  Poi: **"ciuffi di erba sparsi dove i muri toccano il terreno, per creare un distacco meno netto"**. Fatto (numeri miei): ciuffi
  a macchie su circa metà del perimetro, entro un metro dai muri, alti come il prato attorno; mai dentro la stanza. La prima prova
  ne mostrava pochissimi e minuscoli (la torre sta in una radura dove il prato è rado): ora crescono comunque. Visti da terra
  in uno screenshot, lungo la facciata con la porta. Da giudicare.
  Poi: **"non può esserci erba che cresce nella pietra né davanti la porta di ingresso"** ("come potevi intuire anche da solo":
  pensare da sé a dove una cosa non ha senso). Causa: basamento grezzo e soglia sono pezzi solo visivi e la misura dai muri non li
  contava. Fatto: contati tutti i pezzi a terra, ciuffi a 30 cm dalla pietra, nessuno davanti alla porta (3,5 m, 1,6 m per lato).
  Visto da terra in uno screenshot. Da giudicare.
  Poi: **"quando una porta è aperta ci posso passare attraverso. non deve succedere"**; **pavimento di assi di legno**; **una
  mensola con una lanterna come quella in mano, da accendere e spegnere col tasto azione (E)**; quindi **E non apre più la borsa
  (solo TAB) e porte e lanterna si usano con E** (il destro torna solo visuale libera, guardia, mirino). Fatto: la porta spalancata
  è solida nella stanza (mentre gira, il varco resta chiuso); assi di larghezza e tono diversi; mensola sul muro di fondo a destra
  di chi entra, lanterna accesa a ogni partita (scelta mia), che illumina la stanza come quella in mano. Visti di notte dentro la
  torre: assi, mensola, lanterna accesa, porta aperta. Spegnerla e la porta solida solo nelle verifiche. Da giudicare.
  Giudizio: **"ottimo"** (tasto azione, porta solida, assi, mensola e lanterna approvati). Poi: **porta più veloce**; **finestrelle
  laterali più grandi e simili a quella sopra al secondo piano**; **una scala credibile per il secondo piano**, e **lassù una mensola
  con una lanterna**. Fatto (numeri e scelte mie): porta in 0,4 s (era 0,8); finestre a punta con sbarre, conci e davanzale, spostate
  verso la facciata perché la scala passa sotto quella di sinistra; scala di pietra piena in due rampe (lungo il muro sinistro, pianerottolo
  nell'angolo, lungo il muro di fondo) fino a una botola nel soffitto; il corpo sopra, prima pieno, ora è una stanza con la finestra
  davanti aperta, soffitto di assi su travi, mensola e lanterna (ognuna si accende dal suo piano; la luce di un piano non passa
  all'altro). Visti di notte la finestra laterale con la scala e la stanza di sopra con la lanterna; la salita solo nelle verifiche. Da giudicare.
  Giudizio: **"la scala non è credibile purtroppo. Creala esterna"** (non riproporre la scala interna con botola) e **"risolvi i glitch
  quando vicino a una mensola mi giro e improvvisamente vedo il tetto"**. Causa del glitch: spinta dalla mensola, la telecamera saliva
  sopra la testa e passava per la botola della scala interna, lì accanto. Fatto: scala esterna di pietra lungo il retro, dal prato oltre
  lo spigolo fino a un pianerottolo e a una porta ad arco con conci nel muro di fondo del secondo piano; tolte scala interna e botola;
  mensole solo visive (il personaggio ci passa sotto, la telecamera non le sente più); finestre laterali di nuovo al centro dei muri.
  Visti di giorno i gradini, il pianerottolo e la porta in alto; la salita solo nelle verifiche; il glitch non riprovato in gioco. Da giudicare.
  Poi: **scala larga il doppio con un passamano di legno dalle assi irregolari**; **una porta anche al piano di sopra**; **sopra letto,
  mobili, tappeto e quadri**; **sotto un tavolo di legno e almeno due sedie**. Fatto (scelte mie): scala profonda 2,3 m, passamano con
  pali e corrimano ognuno di sezione, tono e inclinazione suoi, a volte manca la traversa bassa; porta di sopra come quella d'ingresso,
  si apre con E dal pianerottolo; sopra letto (lenzuola di lino, coperta di lana), comodino, cassapanca, armadio, tappeto con bordo, tre
  quadri incorniciati; sotto tavolo di tre assi, due sedie e uno sgabello. Immagini nuove per lana, lino e tela dipinta. Stava giocando:
  niente avvii, solo le verifiche (compilate a parte); prestazioni non misurate (la torre vicina passa da circa 126 a 155 mila
  triangoli). Da vedere e giudicare.
  Poi: **scendendo le scale il personaggio sembra volare**; **ancora glitch negli interni vicino agli oggetti girandosi**; **tavolo e lanterna
  sullo stesso lato non riempiono bene la stanza**; **l'armadio sopra deve aprirsi e dare spazio per riporre armi, attrezzi e mele**. Fatto:
  il corpo restava sul gradino di sopra finché il centro non era 20 cm oltre lo spigolo, e poi scendeva piano: ora scendendo una scala segue
  la linea delle pedate, senza ritardo né strappi (misurato nelle verifiche: al massimo mezzo gradino sopra, in media sopra la pedata); la
  telecamera non sente più mobili, mensole e passamano (si ferma solo ai muri); tavolo, sedie e sgabello sotto la finestra di sinistra;
  armadio con due ante vere: E guardandolo lo apre insieme alla borsa, con una griglia ARMADIO di 10 posti accanto (si chiude con TAB, Esc o
  E), contenuto salvato. Visti: tavolo a sinistra e lanterna a destra, pannello ARMADIO accanto alla borsa. Discesa vista solo nelle
  verifiche; le ante aperte non ben viste (buio). Da giudicare.
  29 ottobre 2026, prova: **la scala per il secondo piano a sinistra della porta principale, dove c'era la verandina; la verandina sul
  retro**. Fatto: lungo il fianco sinistro avrebbe coperto la finestra, quindi la scala esce di lato, perpendicolare al muro (pianerottolo
  davanti alla porta di sopra, ora nel muro sinistro, e rampa che si allontana fino a circa 10 m dal centro), passamano su entrambi i lati;
  la verandina girata sul retro; armadio spostato verso il fondo del muro sinistro e un quadro sul muro di fondo; spianata e zona senza
  alberi un po' più larghe. Visto in uno screenshot di giorno dalla facciata. Da giudicare (è una prova).
  Correzione: **la scala a sinistra della torre ma che parte dallo stesso lato della porta principale**: si esce dalla porta, si va a
  sinistra e si sale. Gli ho riassunto come l'avevo capito e chiesto due scelte; ha confermato l'idea ed entrambe le mie proposte:
  **la finestra sinistra spostata sul retro** e **il primo gradino circa un metro davanti alla facciata**. Fatto: scala lungo il fianco
  sinistro dalla facciata verso il retro, pianerottolo davanti alla porta di sopra (ora verso il fondo del muro sinistro), passamano sul
  lato aperto; finestra sul retro sotto la verandina; armadio di nuovo verso la facciata; tolta la scala di traverso. Visto in uno
  screenshot di giorno da davanti a sinistra. Da giudicare.
  Poi (con tre foto): **togliere gli spazi sotto la finestra** (fessure verdi sotto il davanzale, dentro), **nella verandina
  un recinto con 2 maialini, massimo 3, di cui uno piccolo, pavimento di terra brulla**, **una scala che arrivi anche
  all'ultimo piano**, e **torri ben variabili nella disposizione delle scale, nel numero di piani e nell'arredamento**.
  Fatto: le fessure erano la tacca dell'arrotondamento del davanzale contro lo stipite: ora ogni finestra ha anche un
  davanzale di pietra all'interno (visto ingrandito: spariti); la tettoia è un recinto (staccionata solida, mangiatoia,
  terra scura senza erba) con 2-3 maialini, uno piccolo, che non escono mai (verifica; uno visto in uno screenshot); la
  scala dopo il pianerottolo prosegue attorno alla torre, più stretta, gradini di pietra a sbalzo su mensole, pilastri agli
  angoli, fino a un pianerottolo all'altezza del ballatoio e a un varco nel parapetto (dove passa la scala niente ballatoio).
  Torri variate (scelte mie): uno o due piani sopra il pianterreno (circa 4 su 10 con due), scala che sale verso il retro o
  verso la facciata (e specchiata), finestra dei piani alti dove la scala non passa, arredo girato verso la porta, il
  secondo piano è un ripostiglio (botti, casse, sacchi); sulle torri col tetto la scala si ferma all'ultima stanza. Verifiche:
  41 torri salite fino in cima o all'ultimo piano senza battere la testa. Non visti in gioco: la cima, i piani alti, le
  torri variate (lo scatto è venuto nero: ancora la schermata d'apertura). Da giudicare.
  Giudizio: **"la seconda rampa è troppo stretta, e non è semplice salire. In più è possibile cadere nonostante ci sia la
  protezione"**. Fatto: rampe alte larghe 2 m (erano 1,3) e comode come la prima (pedata 0,27, alzata al massimo 0,25;
  erano 0,25 e 0,29); dietro il corrimano una sponda invisibile alta 1,9 m sopra i gradini che ferma il corpo camminando e
  saltando, non le frecce (causa: il corpo si ferma solo contro ciò che sta fra 0,55 e 0,9 m sopra i piedi, e sulle rampe i
  piedi passavano sotto il corrimano; la verifica cadeva già dalla prima rampa, ora no). Con la scala più dolce gli angoli alti
  avevano pilastri di 2 m alti fino a 10 m: ora poggiano su mensole a gradoni. Visto in uno screenshot dal retro. Da giudicare.
  Poi: **"funziona"** (scala larga, comoda e con la sponda: approvata). Brainstorming su modi migliori di fare varianti (anche
  modelli Blender): ho sconsigliato Blender per la torre intera (stile, collisioni e interni da rifare, niente varietà dal
  seme) e proposto di tenerlo solo per pezzi scolpiti. Sua decisione: **"la torre base resti come l'abbiamo fatta e tutte le
  altre abbiano più o meno piani, magari Vedetta, Fattoria, Presidio, Rudere"**, **il Bastione come quinto tipo**, **"nessun
  rudere è proprio senza arredi. Almeno il letto e una lampada ci deve essere sempre"**. Fatto (numeri e dettagli miei):
  Vedetta stretta con 2-3 piani sopra, niente tetto, braciere in cima; Fattoria bassa e larga, 1 piano, tetto d'ardesia,
  sempre il recinto dei maiali e un fienile di lato con covoni e legna (materiale nuovo: fieno); Presidio con 2 piani,
  camerata con 2 letti e armeria (lance, spade, scudi); Rudere con 1-2 piani, ultimo piano col tetto mezzo crollato, arredi
  pochi ma sempre letto, comodino, armadio e una lanterna per piano; Bastione nel mondo con 1-2 piani. Visti in screenshot i
  cinque in fila e il fienile della Fattoria; braciere, armeria, camerata e tetto crollato solo nelle verifiche. Da giudicare.
  Poi: **cercare online modelli di sedie, letti e altri oggetti medievali per arredare le stanze, sempre con licenza
  libera**. Trovati e confrontati (tutti CC0): KayKit Dungeon Remastered (gratis, stesso autore del viandante, ha anche i
  letti), Quaternius Fantasy Props MegaKit Standard (gratis, 94 modelli con texture di legno, metallo, stoffa), Poly Haven
  (troppo realistico e pesante), un pacchetto di 6 mobili decorati, mobili moderni (scartati). Sua scelta: **"procedi con la
  prova KayKit e Quaternius"**. Fatto: `ALONE_PROPS=kaykit` / `=quaternius` arreda il pianterreno della torre di partenza con
  gli stessi pezzi dei due pacchetti al posto di quelli fatti col codice (letto, baule, tavolo con due sedie, sgabello,
  candeliere e piatto, due botti, scaffale); Quaternius disegnato con le sue texture. Visti in screenshot dalla porta: KayKit
  tondeggiante e arancio saturo, Quaternius con le venature del legno. Solo una prova, fuori dal gioco normale. Da giudicare.
  Giudizio: **"kaikit decisamente"**. Poi: **"usa questi, riempi le stanze, sostituisci tutti i mobili creati tranne
  l'armadio e i quadri"** (l'armadio per le ante già pronte). Fatto: tutti i mobili delle torri sono modelli KayKit Dungeon
  Remastered (letti col comodino, tavoli, sedie, sgabelli, bauli, botti, casse, barilotti, candele, bottiglie, piatti,
  stendardi, spade con scudo nell'armeria, materasso a terra nel rudere); restano fatti col codice armadio, quadri, tappeto
  (KayKit non ne ha: proposto di tenerlo) e mensole delle lanterne; i mobili sono solidi per il personaggio, non per la
  telecamera né per le frecce; tolti i file Quaternius della prova. Visti in screenshot pianterreno e camera del Bastione;
  ripostigli, armeria, rudere e stendardi solo nelle verifiche. Da giudicare.
