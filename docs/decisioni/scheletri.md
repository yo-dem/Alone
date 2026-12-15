# Scheletri e spada

Cronaca delle richieste e dei giudizi dell'utente. In ordine di scrittura, non sempre di data; `[gg/10]` è il giorno di ottobre 2026. Una voce può superare quelle prima: conta l'ultima.

- [17/10] 17 ottobre 2026: **rimuovere le casette di prova**, generare sentieri casuali verso **radure con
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
- [17/10] Poi "ci siamo quasi": mantenere questa direzione, migliorare la reattività e accelerare il
  secondo colpo aumentando il ritmo **dopo un colpo a segno**. Togliere la parola **FORZA**:
  **lasciare solo la barra**, senza etichetta né percentuale. Bonus temporaneo e limitato,
  senza tornare ai fendenti frenetici o all'aggancio continuo rifiutati.
  Richiesta successiva: **sinistro = fendente orizzontale ampio e ben visibile, destro = verticale**.
  **Alternando i due tasti il ritmo deve essere molto rapido**; ripetendo lo stesso tasto resta
  quello precedente, incluso il bonus dopo un impatto. La carica resta su entrambi i tasti senza
  cambiare direzione. Con la spada il destro serve quindi al taglio, non alla visuale libera.
  Implementati due tagli scelti, alternanza a 2,4x anche a vuoto e passaggio laterale più leggibile.
- [20/10] 20 ottobre 2026, cambio di idea: **un solo tasto, il sinistro; il destro torna visuale libera**.
  **Un clic rapido durante il fendente deve dare subito un secondo colpo**, annullando l'animazione
  precedente e riprendendo il colpo da capo. Fatto: il clic riavvia il fendente orizzontale appena la
  lama è passata (scelta mia: un clic prima dell'impatto aspetta l'impatto, così nessun colpo va perso);
  la carica piena resta il colpo dall'alto. Da giudicare.
- [20/10] Poi, lo stesso giorno: **effetti di luce durante i fendenti e scintille della spada sul bersaglio**;
  **gli scheletri si alternano: mai insieme, a volte uno sostituisce l'altro**; **di notte sorgono a
  caso attorno al personaggio, a una certa distanza**, e **all'inizio non si accorgono del giocatore,
  a meno che non ci passi vicino mentre sono girati verso di lui**. Fatto (numeri miei): scia azzurrina
  della lama con luce che illumina attorno, scintille arancio e lampo caldo all'impatto; cambio di
  turno con probabilità 35% dopo ogni colpo o respinta (sempre dopo 3 colpi o a terra); gruppi di 1-3
  a 30-45 m, che vagano entro 8 m e si accorgono entro 9 m in un cono di ±60° o se colpiti. Non più
  legati ai boschi. Da giudicare.
- [20/10] Poi: **niente raffica continua di fendenti**: su sua proposta il clic riavvia il colpo solo dopo
  l'**80%** dell'animazione (prima viene ignorato, non messo in coda: scelta mia); **lo scheletro in
  difficoltà rompe l'ingaggio, scappa a nascondersi e poi torna subito ad attaccare**, con
  **rigenerazione** che renda utili le fughe. Fatto (numeri miei): fuga sotto il 40% di salute, al
  massimo due volte, dietro un tronco lontano dal giocatore; nascosto guarisce 1,2 colpi al secondo e
  torna all'80% (o dopo 12 s, o subito se lo si trova); fuori dalla fuga 0,35 al secondo dopo 2,5 s
  senza colpi. Da giudicare.
- [20/10] Giudizio: **"ottimo"** (spada all'80% e fughe approvate per ora). Poi: **colpo critico più facile**;
  tenendo premuto a volte la barra non si caricava (la pressione durante un fendente andava persa).
  Ora la pressione tenuta durante un fendente carica, la barra si riempie in 0,6 s (era 1,1 s) e il
  colpo che abbatte vuole la barra piena, che pulsa (prima bastava il 65%: scelta mia). Da giudicare.
- [20/10] Poi, sua proposta: **parata col destro** (con la spada in mano; con gli altri attrezzi il destro resta
  visuale libera): niente danno dallo scheletro davanti, ma **restando in parata troppo a lungo un altro
  arriva da dietro**; e **catena di clic** (il vecchio no alla parata del 17 ottobre riguardava il sistema
  complesso: questa è voluta da lui, minima, senza tempi né resistenza). Fatto: guardia frontale di ±70°,
  dopo 1,5 s uno gira alle spalle; catena orizzontale, diagonale, affondo (un orizzontale "da sinistra"
  non esiste nel pacchetto). Posa di guardia presa dal fendente diagonale (quella del pacchetto alza lo
  scudo col sinistro); da dietro la lama si vede poco. Contrattacco dalla guardia, affondo in corsa e
  colpo in salto proposti e non chiesti per ora. Da giudicare.
- [20/10] Giudizio: **la parata deve abbassarlo e mettere la spada davanti al viso con la punta verso sinistra**;
  la catena a raffica mostrava solo due tipi, **manca del tutto il colpo da destra a sinistra**. Fatto:
  accovacciata e lama orizzontale verso sinistra (davanti al mento: il braccio del modello non arriva
  più avanti del viso); rovescio da destra a sinistra (l'orizzontale riprodotto al contrario), catena di
  quattro (orizzontale, rovescio, affondo, diagonale) e mezzo secondo in più per proseguirla. Da giudicare.
- [20/10] Giudizio: **posizione della spada rispetto al viso "perfetta"** (non toccarla); **la postura accovacciata
  non è realistica: piegato in avanti, guardingo**; **ricevere colpi deve spingere indietro** come accade
  agli scheletri; **il rovescio parte in alto a destra e finisce in basso a sinistra**; movimenti
  **realistici e reattivi**. Fatto: busto in avanti di 0,4 rad con la testa che guarda avanti, ginocchia
  meno piegate; spinta di 1 m a colpo preso (0,45 m se parato) con una reazione del corpo; rovescio
  diagonale costruito sul passaggio orizzontale al contrario col braccio alzato all'inizio. Da giudicare.
- [20/10] Giudizio: **il busto non si piega quasi per niente e l'altezza in guardia è la stessa**: "accentua
  moltissimo", "quantomeno rendilo visibile"; **il rovescio non si vede affatto** (sembrava quasi
  verticale); **il colpo forte non deve essere solo dall'alto: a caso come gli altri** (mai deciso che
  fosse verticale). Regola: le pose vanno rese ben visibili da dietro, non accennate. Fatto: ginocchia
  piegate a fondo (bacino giù quanto i piedi salgono, calcolato sullo scheletro), busto 0,75 rad avanti;
  rovescio con torsione del busto e braccio da alto a destra a basso a sinistra, più largo; colpo forte
  a caso fra dall'alto, orizzontale, rovescio e diagonale, mai lo stesso due volte di fila. Da giudicare.
- [20/10] Giudizio: **"ottimo"** (guardia, rovescio e colpo forte casuale approvati per ora). Poi: **ucciso da uno
  scheletro il personaggio cade a terra, sprofonda come loro e riappare al punto di partenza**. Fatto
  con gli stessi tempi degli scheletri (caduta 0,8 s, a terra, sprofonda nell'ultimo 1,3 s di 4,5).
- [20/10] Poi: **"se continuo a spammare colpi voglio vedere un continuo flusso di colpi rapidi, assortiti"**
  (supera la regola dell'80% che ignorava i clic anticipati: ora il clic resta in attesa e parte
  all'80%) e **il rovescio deve partire con la punta verso l'esterno**, non verso l'interno. Fatto:
  colpi leggeri a caso fra i quattro, mai uguali di fila (sostituisce la catena fissa), in sequenza a
  ritmo 1,6; rovescio che parte con la spada sopra la spalla destra, punta in fuori. Da giudicare.
- [17/10] Giudizio: **"ottimo"**. Poi, richiesta sua (supera il no del 17 ottobre a parate e schivate, che era
  il sistema complesso del giocatore): **anche gli scheletri parano ogni tanto, come me; parato il mio
  colpo fa il 50% del danno, ma c'è; a volte schivano o mi girano attorno per prendermi alle spalle o
  di fianco**. Fatto (numeri miei): al fendente quello davanti para nel 30% dei casi o schiva nel 20%
  (non più di una volta ogni 1,5 s); il colpo forte rompe la parata; l'attaccante nel 35% dei casi
  prima gira di fianco o alle spalle. Da giudicare.
- [21/10] 21 ottobre 2026: chiesto se esistesse un modello con più animazioni; scaricati da me (su sua richiesta:
  "non puoi scaricare tu i pacchetti?") KayKit Character Animations 1.1 e Adventurers 2.0 Free, entrambi
  CC0: 131 animazioni per il nostro scheletro, ma **nessun colpo di spada nuovo** (la mischia è quella che
  avevamo); nuove l'arco e le magie, schivate e corsa laterale, animazioni da scheletro, sedersi e
  sdraiarsi. Per altri colpi di spada resterebbe Mixamo o Quaternius da adattare in Blender (non
  installato). Poi: **prova dell'arco** confermata: tasto 4, tieni premuto il sinistro per tendere
  (barra), rilascia per scoccare verso il "+", frecce infinite che colpiscono gli scheletri e si piantano
  in terra o negli alberi. Fatto; i tasti di prova scalano di uno (5 stella, 6 pioggia, 7 neve, 8 volo).
  Da giudicare. Da dietro, in mira, l'arco si vede poco: proposta (non fatta) la visuale sopra la spalla.
- [24/10] Giudizio: **"ottimo lavoro"** (arco nello zoom approvato). Poi: **la spada in prima persona mostra il manico e non nasconde
  che manca la mano**. Fatto come per l'arco: più grande (1,15 invece di 0,8) e più bassa, la guardia sotto il bordo dello
  schermo, sale solo la lama. Visto a riposo; fendenti e parata non visti. Da giudicare.
- [24/10] Giudizio: **"bene ottimo"** (spada approvata). Poi: **"Non riesco mai a trovare uno scheletro. Aumentiamo la probabilità
  che questi si palesino del 50%"**. Fatto: di notte gruppi una volta e mezza più frequenti (uno ogni 40-100 s invece di
  60-150, il primo entro 6-40 s); tetto invariato (7, 5 entro 50 m). Da giudicare.
- [16/10] 16 ottobre 2026: **nemici della notte, gli scheletri KayKit** (scelta sua; il vecchio no ai nemici dei camminatori non
  vale più per questi). Sue regole: **la spada li colpisce, servono 10 colpi; loro con 5 colpi mi azzerano; appaiono di notte
  vicino ai boschi; se mi vedono mi seguono finché uno dei due muore; a 50 m mi perdono e tornano al bosco d'origine; ne
  appaiono 2 o 3; per ora solo il sole li fa ritirare, correndo al centro dei boschi dove spariscono; tutti e quattro,
  assortiti**. Fatto (numeri miei: vista 20 m, corsa 4,5 m/s, un colpo ogni 1,7 s, un gruppo alla volta, il "bosco" è un posto
  con almeno 5 alberi in 14 m). Da giudicare.
- [16/10] Poi: **"li ho visti"**. Richieste: **non devono ammassarsi** (fatto: 1,6 m fra loro), **velocità diverse** (fatto: 0,8-1,2
  ciascuno), **io devo colpirli più velocemente, con fendenti veloci di varia natura** (fatto: sei fendenti di 0,26-0,36 s,
  erano quattro di 0,45-0,6), **loro danno un po' di colpi e poi si fermano a riposare, schivando un po'** (fatto: raffiche di
  2-3 colpi, riposo 1,5-2,5 s di lato, schivano un terzo dei colpi mentre riposano), **altri devono sorgere nei boschi ogni
  volta che mi avvicino** (fatto: ogni bosco entro 70 m ha il suo gruppo, al massimo 9 scheletri; un bosco si ripopola un
  minuto dopo). Numeri miei. Da giudicare.
- [31/10] **"Mentre si combatte è come se il pivot fosse centrato. Voglio sempre far capire che la mano che opera la spada è la destra, è da lì che deve arrivare ogni colpo ed è da lì che dovrebbe essere centrata la spada"**. Causa: nel gioco la mano stessa attraversava lo schermo fin oltre il centro. Fatto: in prima persona la mano resta in basso a destra (si sposta al massimo di circa 8 cm verso sinistra, 16-20 cm in su), con l'impugnatura sotto il bordo dello schermo, e la lama gira attorno a lei: cinque colpi riscritti e parata, posa a riposo invariata. Primo tentativo con la mano più alta scartato: mostrava guardia e manico, che l'utente vuole nascosti. Visti solo fotogrammi fermi sovrapposti; il rovescio della versione finale non è stato fotografato, e il movimento vero, la velocità e i colpi su un bersaglio non sono provati. Da giudicare.
- [31/10] **"In prima persona non vedo gli effetti di luce della spada. Mettili anche all'ascia e fai sì che possa essere usata anche quella per combattere gli scheletri, e anche il piccone. Con efficacia decrescente. La spada massima, l'ascia al secondo posto poi il piccone e infine a egual posto i colpi di oggetti tenuti in mano come legno o pietra"**. Fatto: scia e luce di spada e ascia anche in prima persona (visti in screenshot a metà colpo, di notte). Numeri miei: per colpo 1, 0,6, 0,4, 0,2; in prima persona ogni colpo di attrezzo vale meno perché è più rapido, altrimenti l'ascia superava la spada: per secondo circa 1,2, 0,86, 0,57, 0,29 (senza carica). Raggio 2 m. Scelte mie: la pietra non esiste come oggetto, oggi vale solo la legna; mela, arco e mano vuota non colpiscono; carica e parata solo con la spada; piccone senza scia; la legna fa meno scintille. Colpi veri su uno scheletro non provati in gioco. Da giudicare.
- [09/11] **(Dopo il brainstorming su un personaggio che parla, testo sopra la testa "alla Monkey Island" con un carattere in stile) "Prova ad aggiungere due scheletri all'ingresso della torre principale e, con del testo sopra la testa, fai in modo che possa interagire con loro inventando una brevissima quest linguistica da completare prima di sbloccare l'ingresso. È fattibile?"**. Fatto, come prova: un guardiano (guerriero) e un mago fermi spalla a spalla davanti alla porta di La Torre, che si girano verso il giocatore; con E si parla a quello guardato e si passa alla frase dopo. Il guardiano chiede la parola segreta; il mago, "da quando è morto", parla al contrario: "ANRETNAL E ATERGES ALORAP AL". Risposte coi tasti 1-3: prima del mago "APRITI SESAMO" e "NON LA SO", dopo ANRETNAL, LUCERNA, LANTERNA (ognuna sbagliata ha la sua battuta). Detta LANTERNA, il mago dice "!OVARB", si fanno da parte e la porta si apre; prima resta chiusa a chiave. Si salva. Scelte mie: testo colorato sopra la testa senza fumetto (oro il guardiano, lilla il mago), una lettera alla volta, risposte in basso; il carattere è ancora quello a pixel dell'HUD (maiuscole, senza accenti): quello in stile è il passo successivo se la prova piace. Niente luce spettrale attorno a loro. Visto in foto (frase sopra la testa, risposte); non provati in gioco il tasto E, le risposte e lo spostamento di lato. Da giudicare.
- [15/12] **"creiamo un nuovo branch che chiamiamo master. In questo branch dobbiamo sfoltire. Elimina tutto il codice non utilizzato. comprese le galline che eventualmente recupereremo dagli altri branches. Dove vedi codice irraggiungibile eliminalo. Elimina anche gli scheletri a guardia del castello e tutta la logica ad essi associata (dialoghi ecc) verifica il motivo per cui lo startup dell'applicativo impiega a volte anche 10 secondi..."** Sul ramo `master` (nato da `main_line`, che conserva tutto) tolti i due scheletri di guardia di La Torre con dialoghi, parola segreta, porta chiusa (`Doorway.Locked`), `GateOpen` nel salvataggio, `ALONE_GATE` e le verifiche. Restano gli scheletri della notte. Da giudicare.
