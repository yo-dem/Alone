# Inventario, borsa e HUD

Cronaca delle richieste e dei giudizi dell'utente. In ordine di scrittura, non sempre di data; `[gg/10]` è il giorno di ottobre 2026. Una voce può superare quelle prima: conta l'ultima.

- [24/10] Poi, **interfaccia** (discussa prima del codice): la colonna dei riquadri non è un inventario. Deciso: **la fila degli
  attrezzi sparisce** (compare 1,6 s quando si cambia attrezzo o lanterna, poi scivola fuori a sinistra), **frecce
  rimaste vicino al mirino**; **sacca col TAB** per i collezionabili (mele, blocchi quando torneranno, drop di scheletri e
  animali cacciati): **le mele si raccolgono passandoci sopra**, dalla sacca si mettono nello **slot "in mano"** come
  pila e **si mangiano col sinistro**; la mano si ricarica solo finché la pila in mano ha altre mele (alla Minecraft).
  Fatta la prima parte (vista in uno screenshot); la sacca è il passo successivo.
- [24/10] Giudizio: **"non mi piace il numero sul mirino"** (non riproporlo); **gli attrezzi sempre visibili in alto** (fila in
  alto a sinistra coi 4 attrezzi e la lanterna, riquadro su quello in uso; supera la fila che sparisce), **la mela della
  salute a destra come prima**, **a sinistra la colonna degli oggetti, sempre visibile** (per ora solo le 10 frecce),
  **passando su una mela finisce lì e la si mangia selezionandola (in mano) col sinistro**; selezione con la rotellina,
  dopo gli attrezzi (sue risposte). Il TAB per ora non serve. Fatto: tasto E tolto (scelta mia: la raccolta lo
  sostituisce); la mela in mano si vede nella mano destra. Visto il HUD in uno screenshot; raccolta e mangiare solo nelle
  verifiche. Da giudicare.
- [24/10] Giudizio: **"non mi piace ancora la gestione del menu"**. Nuovo disegno suo (supera i due precedenti): **attrezzi a sinistra
  come prima, nell'ordine spada, arco, accetta, piccone** (tasti 1-4), **staccata la lanterna**; **in basso 4 caselle in
  orizzontale per gli oggetti raccolti, all'inizio 10 frecce e 5 mele**; **TAB apre una finestra con 20 posti vuoti, gioco in
  pausa**, si spostano gli oggetti fra le caselle in basso e la sacca **col mouse, che compare solo lì, con un cursore in
  stile del gioco** (non quello del sistema). Fatto: cursore a freccetta di pixel; un clic prende, posa, unisce o scambia; la
  rotellina dopo gli attrezzi passa alle caselle piene in basso (scelta mia, come deciso prima per le mele); l'arco usa le
  frecce ovunque siano (come Minecraft, scelta mia). Vista la sacca aperta in uno screenshot (`ALONE_BAG=1`). Da giudicare.
- [24/10] Poi, alla mia domanda se la colonna degli attrezzi fosse ridondante: **"mi convince"** la **barra unica in basso** come in
  Minecraft (attrezzi, stacco, 4 caselle degli oggetti, la lanterna in una casella più piccola in fondo: scelta mia), con
  **quadrati più piccoli e più in basso** e **la terza persona che mostri meglio il personaggio, senza che la barra lo
  copra**. Fatto: caselle 21 invece di 26, a 4 px dal bordo; telecamera più indietro (2,8 invece di 2,2 per lo zoom), con
  la stessa distanza minima e massima di Ctrl + rotellina. Visto in uno screenshot: il personaggio intero sopra la barra. Da giudicare.
- [25/10] Poi: **l'oggetto trascinato non deve spostarsi rispetto al mouse**: resta nel punto in cui l'ho preso. **Inventario in mano
  uniforme, "nessuna distinzione tra un'accetta o una mela"**: anche l'arco, con le sue frecce, si sposta o va in sacca come
  tutto il resto; **numerate tutte le caselline**. Fatto: 8 caselle uguali in basso numerate 1-8 (all'inizio spada, arco,
  ascia, piccone, mele), poi la lanterna (F); tasti 1-8 per le caselle, quindi **i tasti di prova stella, pioggia, neve, volo
  passano a F5-F8** (scelta mia); gli attrezzi non si impilano (si scambiano); il numero delle frecce sta sull'arco ovunque
  sia. Visto in uno screenshot (sacca aperta, mele trascinate). Da giudicare.
- [25/10] Poi: **"se alcune icone non sono assolutamente ben visibili ingrandiamo tutto"**. Fatto: caselle della barra 36 (erano 31),
  della sacca 30 (erano 26), modellini più grandi nelle caselle; l'arco (disteso col lato lungo verso l'occhio, quasi
  invisibile) ora è dritto di piatto e dondola invece di girare. Visto in screenshot. Da giudicare.
- [25/10] Poi: **nella sacca un oggetto conservato deve essere perfettamente di profilo, intero e riconoscibile al volo**
  (la spada girando si vedeva di taglio), **e anche durante il trascinamento** come starebbe nella sacca. Fatto: nella sacca
  e trascinati gli oggetti sono fermi, di profilo pieno, in diagonale con la testa in alto a destra (come le icone di
  Minecraft: scelta mia); nella barra continuano a girare (non chiesto di cambiarla). Visto in uno screenshot. Da giudicare.
- [25/10] Poi: **ferme e di profilo anche le icone della barra** (fatto, anche la lanterna); **con la mela in mano il braccio si
  piega** (sembrava l'idle con la mela attaccata alla mano: ora braccio avanti e gomito piegato, mela sollevata al fianco);
  **gesto di riporre/prendere anche fra mano libera e mela**, come fra gli attrezzi (fatto; mangiata l'ultima la mano si
  svuota senza gesto: scelta mia). Visto da dietro in uno screenshot (`ALONE_APPLE=1`); il gesto non visto. Da giudicare.
- [26/10] 26 ottobre 2026: **correndo la mela deve muoversi col braccio** (la posa presa dall'idle teneva il braccio fermo) e **non
  era nella posizione giusta rispetto alla mano**. Fatto: braccio alzato e gomito piegato sopra l'animazione, che continua
  a oscillare; la mela sopra il pugno (centrata nella presa lo copriva del tutto). Visto da dietro, fermo; la corsa non vista. Da giudicare.
- [30/10] Poi: **"cambiamo paradigma"**: **colonna verticale a sinistra di 5 posti**, **spada, arco, ascia e piccone fuori dalla sacca,
  sempre nei posti 1-4, scambiabili fra loro trascinandoli**; **il 5 è la mano libera o un oggetto preso dalla sacca**;
  **lanterna F come ultimo riquadro**. Supera la barra di 8 caselle in basso. Fatto (scelte mie): all'inizio la mano è libera e
  le 5 mele stanno nella sacca; le mele raccolte vanno con quelle in mano, se ci sono, altrimenti nella sacca (mai da sole nella
  mano libera); tasti 1-5, rotellina sui cinque posti; colonna centrata in altezza. Vista in screenshot (colonna e sacca aperta). Da giudicare.
- [30/10] Poi: **gli oggetti gettati cadono a terra davanti, abbastanza lontani da non rientrare al volo** e **niente drag and drop:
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
- [30/10] Poi: **anche il tasto E apre la sacca** (TAB resta) e **sullo schermo si chiama BORSA**. Fatto; README aggiornato.
- [30/10] Poi: **finita una mela, se nella pila ce ne sono altre, il gesto di prendere la successiva** ("se no sembra strano").
  Fatto: la mano resta vuota un attimo e il gesto del cambio porta avanti la mela nuova. Non visto in gioco. Da giudicare.
- [30/10] Poi: **nella borsa, posando un oggetto preso su un altro, il secondo resta preso sul cursore** (come Minecraft), non va
  dove stava il primo. Fatto; anche quanto non entra in una pila resta preso (scelta mia). Solo nelle verifiche. Da giudicare.


- [10/10] Decisione dell'utente del 10 ottobre 2026: **niente più inventario**. Le mele si mangiano da terra con il
  tasto sinistro "che preme la mela, come per raccoglierla": il gattino la consuma a morsi finché sparisce.
  La mela non finita torna intera e non dà vita; alla morte non esistono più i meccanismi di prima (niente
  da lasciare a terra). Sostituisce quanto scritto sotto su inventario, tasto destro e metà dei materiali.
  I primi maialini non si trovavano (piccoli, nell'erba alta): ora stanno sui prati bassi e sono più grandi.

- [15/10] Subito dopo: **riquadri degli attrezzi di nuovo a sinistra, col riquadro della lanterna accanto**, e gli
  attrezzi nei riquadri **tridimensionali che ruotano lentamente** (fatto). Poi: "crea un primo esempio di
  sentiero... vicino allo spawn point. Devo capire se mi piace un'idea che ho in mente": fatto un sentiero di terra
  battuta che parte 4 m davanti alla partenza e serpeggia per circa 260 m fino al bosco (larghezza, colore e
  sassolini scelti da me). Da giudicare: chiedergli qual è l'idea prima di estenderlo.
- [6/10] Sopravvivenza (tappa 1, fatta in forma minima il 6 ottobre 2026 con carta bianca: l'utente non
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
- La mela resta a cubetti ("pixellosa"): la prova della mela tonda, anche rossa e lucida, è stata
  rifiutata il 7 ottobre 2026 ("molto meglio quelle di prima") e tolta dal codice.
- [31/10] **"si è persa la crocetta/mirino che mi piaceva tanto. Ripristinala"**. Causa: compariva solo con un attrezzo o l'arco, ed era tenue al 35% se nulla era a portata; in prima persona all'aperto quasi non si vedeva. Fatto: sempre visibile e piena, anche a mani vuote e in acqua. Scelta mia: ho inteso la crocetta al centro, non la vista dello zoom dell'arco (che non è cambiata). Da giudicare.
- [31/10] **"Quando muovo la rotella mi aspetto un movimento inverso"**: invertita; rotella in su sale nella colonna, in giù scende. Non provata in gioco (aperto dall'utente). Da giudicare.
- [31/10] **"Se il mondo non è in modalità ricordami al rientro devo trovare tutto di default"**. L'opzione è "Salvataggio del mondo": nel salvataggio dell'utente era SI (il tavolo restava rotto per quello). Con NO si azzerava già il mondo, ma restavano salute e oggetti: ora con NO non resta nulla, solo le opzioni. **"Possa vedere in mano il pezzo di legno se lo seleziono"**: fatto, un cubetto di legno; in prima persona in basso a destra (non c'è il braccio), da dietro in mano come la mela. Da giudicare.
- [31/10] Giudizio sul legno in mano: **"si muove in maniera strana a seconda di come mi muovo"**, **"deve essere più grande, proprio come era tempo fa, per nascondere il fatto che non ho una mano visibile"**. Causa: era disegnato nel mondo. Fatto: ripreso il codice dei blocchi in mano di allora (0,3 m, stessa posizione), sopra tutto, con la vista e l'oscillazione degli attrezzi. Da giudicare.
- [31/10] **"Quando spacco qualcosa e ne raccolgo i pezzi (attualmente legna) questa deve finire in uno slot disponibile del mio inventario a mano. Se non ce ne sono disponibili deve finire nella borsa"**. Fatto: la legna va prima su una sua pila nella colonna, poi nel primo posto vuoto della colonna, anche la mano libera; poi la borsa. Scelte mie: le mele restano come deciso il 30/10 (mai da sole nella mano libera); anche la legna gettata e ripresa segue la nuova regola; una pila già in borsa non ha la precedenza su un posto libero della colonna. Solo nelle verifiche, gioco aperto dall'utente: non provato in gioco. Da giudicare.
- [01/11] **Prendendo la lanterna non si vede nessuna animazione, e cambiando attrezzo si anima anche la mano della lanterna: quella non deve, è già in mano**. Fatto, in prima persona: il cambio attrezzo muove solo la mano destra; con F la lanterna sale da sotto lo schermo in 0,3 s, e scende allo stesso modo quando si posa (scelta mia, come anche quando si nuota o si mangia). In terza persona non cambia nulla. **Non provato a schermo**: serve il tasto F, che non si può premere da qui. Da giudicare.
- [01/11] **"All'avvio del mondo, se non è premuta la selezione dell'auto salvataggio, si deve partire con solo l'arco in mano. Tutti i tool e una mela devono essere nell'armadio della prima torre"**. Fatto: arco nel posto 1, in mano; nell'armadio di La Torre spada, ascia, piccone e una mela. Scelte mie: stessa partenza per ogni mondo che parte da zero, quindi anche "Nuova partita" con salvataggio su SI (un mondo salvato resta com'era); le 10 frecce restano con l'arco; la lanterna resta sul tasto F, non è un oggetto da riporre. Da giudicare.
- [01/11] **"Crea un oggetto acciarino nella mia borsa. Voglio usarlo per accendere fuochi esterni... Quando porto l'acciarino alla torcia questa si deve accendere"**. Fatto: un attrezzo solo, all'ultimo posto della borsa, modello fatto di blocchi (i pacchetti non ne hanno). Scelta mia: basta averlo in mano sulla colonna e arrivare entro 1,7 m dalla torcia, senza tasti. Provato con l'acciarino messo in mano da una variabile di prova: non provato il passaggio dalla borsa alla colonna a mano. Da giudicare.
- [01/11] **"Per l'acciarino cerca un modello CC. Possibilmente in linea con il resto. Poi per accendere devo non solo avvicinarlo ma premere azione. Azione su una torcia accesa la spegne"**. Fatto: E sulla torcia guardata, da vicino come le lampade: accende con l'acciarino in mano, spegne con qualsiasi cosa in mano. Supera "basta avvicinarsi" e "accese per sempre". Modello trovato: "Flint & Steel" di Osian CG (Sketchfab, CC Attribution, 852 facce), https://sketchfab.com/3d-models/none-182d712130804df8ac9b1343e9a1d127: serve il login per scaricarlo, l'utente deve scaricarlo; va citato l'autore. Scartati: quelli copiati da Minecraft, quelli museali (troppo pesanti o non commerciali). Pacchetti CC0 (KayKit, Quaternius, Kenney): nessun acciarino trovato. Finché non c'è resta quello a blocchi. Non provato con il tasto vero, solo le regole nelle verifiche.
- [01/11] **"Puoi scaricarlo tu?"**, poi **"allora scaricane un altro"**. Sketchfab vuole il login (401). Cercati senza login: OpenGameArt, tutte le parole chiave nelle sue 3D Art e nell'indice CC0 da 2740 voci (nessun acciarino; solo un accendino moderno, "lighter", e un acciarino da collana di Hunger Games su Thingiverse, CC BY-SA, scartato per il marchio). Nulla scaricato, codice non toccato. Scelta all'utente: scaricare il modello di Osian CG, darmi il token, o ridisegnare l'acciarino a C.
- [01/11] **"Invece usiamo una torcia che teniamo in inventario, appena la tiriamo fuori si accende e poi la possiamo usare per accendere le altre torce. Poi ci inventiamo un modo per spegnerle"**. Fatto: l'acciarino è tolto, al suo posto una torcia nell'ultimo posto della borsa (i salvataggi con l'acciarino la ritrovano), modello nostro come quelle sui muri, accesa quando è in mano, spenta in acqua; E su una torcia spenta l'accende. Scelta mia: E su una accesa continua a spegnerla finché non si decide un altro modo. Non provato col tasto vero.
- [01/11] **"La fiamma che hai usato nella torcia che tengo in mano è brutta. Molto meglio quella che usi sulle vere torce... l'asta è troppo sottile e uniforme, dovrebbe essere un po' più spessa e conica verso l'alto"**. Fatto: stesse lingue di fuoco delle torce sui muri, ma che seguono la mano; asta rotonda, 11,6 cm alla base e 6 in cima. Scelta mia: "conica verso l'alto" intesa come più stretta salendo. Da giudicare.
- [01/11] **"La torcia ha un legno troppo omogeneo, hai fatto di meglio con la trama delle porte, più bella e naturale"**. Fatto: l'asta prende i colori dalla stessa trama delle porte, con venature, nodi e crepe, cotta nei vertici. Limite: l'asta occupa circa 40 pixel, la trama vera si scioglieva e ho allargato le venature e aumentato il contrasto: resta più semplice di una porta vista da vicino. Una vera immagine sull'asta sarebbe il passo successivo. Da giudicare.
- [02/11] **"La torcia è davvero brutta. Falla come quella di minecraft, ovvero un pezzo di legno squadrato che termina col fuoco e la parte superiore incandescente per il fuoco"**. Fatto: bastone quadrato a pixel grandi (2 per 16, da 4 cm), ogni pixel uno di quattro marroni, l'ultima fila di legno bruciata, le due in cima incandescenti (arancio, poi giallo, e la faccia di cima gialla) che brillano da sole; il fuoco di prima (quello delle torce sui muri) parte dalla cima. Torcia alzata di 15 cm nella visuale in prima persona, perché più corta. Solo la torcia in mano: quelle sui muri restano com'erano. Visto di giorno e di notte in prima persona; non vista in terza persona né nell'icona. Da giudicare.
- [02/11] **"Fai in modo che se ho la torcia in mano sia il mouse a far accendere le altre torce o spegnerle. Magari tasto sinistro per accendere e destro per spegnere"**. Fatto: con la torcia in mano, sinistro accende la torcia guardata da vicino, destro la spegne; il tasto E non tocca più le torce. Scelta mia: senza la torcia in mano non si spengono. Coperto dalle verifiche; non provato col mouse vero. Da giudicare.
- [02/11] **"Rendi lo spessore della torcia che ho in mano maggiore"**: il bastone passa da 8 a 13 cm di lato (stessa altezza), fuoco un po' più largo. **"Quando mi allontano da una luce, dopo un po' vedo nettamente disattivarsi l'illuminazione dinamica"**: le luci si spegnevano di colpo a 40 m (e oltre le 10 più vicine); ora sfumano nell'ultimo terzo della loro portata, le torce all'aperto illuminano e mostrano il fuoco fino a 90 m, e la più lontana fra le 10 sfuma quando l'undicesima le si avvicina. Numeri miei. Non visto in gioco. Da giudicare.
- [02/11] **"Quando accendo una fiaccola la torcia deve muoversi verso la fiaccola... la mia mano deve spingere la torcia verso l'innesco, una animazione semplice, che resta in posa finché tengo il pulsante premuto. Le torce poi possono essere spente anche senza la torcia in mano, usando il tasto destro"**. Fatto: tenendo premuto il sinistro con la torcia in mano, la torcia va avanti verso il centro della vista inclinando la cima (in terza persona il braccio si alza davanti) e resta lì finché si tiene premuto; quando è quasi tutta fuori accende la torcia guardata. Il destro spegne quella guardata con qualsiasi cosa in mano. Scelte mie: il gesto parte anche senza una torcia davanti; accende alla fine della spinta, non al clic. Non visto in gioco né provato col mouse vero. Da giudicare.
- [02/11] **"Ancora se mi allontano dalle fiaccole vedo spegnersi l'illuminazione degli oggetti attorno"**: le luci erano scelte fra le più vicine al giocatore, anche alle spalle, e tagliate a 40 m (poi sfumate fino a 90). Ora contano quelle che la vista può vedere, le più vicine all'occhio, 12 al massimo; le torce illuminano fino a 250 m (le lampade nelle stanze fino a 60) e il fuoco si vede altrettanto lontano. Non misurato: il costo in FPS va verificato. Da giudicare.
- [02/11] **"Quando ho due fonti di luce vicine (lanterna in mano e scheletro, o lanterna e torcia in mano) la luce si moltiplica troppo, rendendo accecante la scena"**: le luci non si sommano più per intero: la più forte resta piena, le altre aggiungono il 30% della loro (anche negli aloni). **"Quando allungo la torcia non si deve vedere la sua fine"**: la posa spinta è più bassa e inclinata meno (0,45 rad invece di 0,7), il fondo resta sotto il bordo dello schermo (calcolato, non visto). **"In terza persona la torcia è troppo grande e agganciata alla mano da troppo in basso"** (con screenshot): in terza persona è grande il 55% e la mano la tiene più vicino al fondo, così sta più in alto; il fuoco si rimpicciolisce con lei. Ho inteso "da troppo in basso" come la torcia che pende troppo in basso rispetto alla mano. Non visto in gioco: l'utente stava giocando. Da giudicare.
- [02/11] **"In terza persona la posa della torcia è orribile. Il braccio è a riposo come non tenesse niente, la torcia non è inclinata e quindi lo attraversa"** (con screenshot). Fatto: il braccio si scosta dal corpo come con la spada e si alza un poco; la torcia sta nel pugno, dritta, inclinata un po' in avanti e in fuori, così non attraversa né braccio né corpo; spingendo si inclina di più in avanti e il braccio si alza davanti. Prima prova: con l'orientamento della mano, come la spada, stava orizzontale; tolto. Visto in foto da dietro di giorno e di notte (con tutte le torce accese: niente accecamento, le torce lontane illuminano). Non visto: la spinta col tasto premuto. Da giudicare.
- [02/11] **"In terza persona la mano che tiene la torcia è ancora a riposo, non ha un minimo di inclinazione in avanti tipica di chi porta un oggetto in mano"**. Fatto: gomito piegato con l'avambraccio in avanti (come per la mela), braccio un po' alzato e aperto di poco (prima aperto quanto con la spada, troppo); la torcia sta davanti al corpo fra vita e petto. Spingendo il braccio si distende. Visto in foto da dietro, di fronte e di tre quarti (variabile di prova nuova ALONE_TURN). Non vista in movimento né la spinta. Da giudicare.
- [03/11] **"Anche adesso ogni volta che guardo una fiaccola accesa e mi allontano a un certo punto vedo spegnersi improvvisamente l'illuminazione attorno alle fiaccole"**. Trovato con le foto dopo che l'utente ha chiuso il gioco: le luci di lampade e torce erano al massimo 12 (di 16 nello shader) e il borgo ne ha una ventina; allontanandosi ne entrano in vista di più e quelle oltre le 12 più vicine non illuminavano niente. Ora 28 (32 nello shader). Visto: il muro della torre accanto alla sua torcia ora è illuminato, prima era buio. Costo: dalla partenza di notte con tutte le torce accese 216-218 FPS prima, 196-198 dopo (circa 9%). Non provato camminando. Da giudicare.
- [06/11] **"Quando clicco sul baule o sull'armadio, prima di vedere la schermata per i trasferimenti voglio vedere l'animazione di apertura del baule o dell'anta, poi appare la schermata"**. Fatto: E fa partire l'apertura (le ante dell'armadio in 0,4 s, il coperchio del baule in 0,6 s, durate già esistenti) e la schermata compare quando sono del tutto aperti. Scelta mia: se intanto ci si allontana oltre 3 m il mobile si richiude e la schermata non compare; E premuto di nuovo durante l'apertura non fa nulla. Non visto in gioco: il gioco era aperto, nessun avvio né screenshot. Da giudicare.


[07/11] **"La vita deve scendere di 5 punti percentuali per volta durante il freddo o il caldo estremi. Quando ho una mela in mano in prima persona voglio vederla come si vedono i tools o la torcia. Per test voglio creare una barra che indichi la salute... Deve sostituire l'attuale percentuale con la mela... una barra con sopra la percentuale di salute, poi sotto la barra con la temperatura ambiente e del corpo"**. Fatto: il freddo e il caldo tolgono la salute a 5 punti per volta, con la stessa velocità media di prima. In prima persona la mela in mano sta dove stava il pezzo di legno, oscilla come gli attrezzi, rimpicciolisce a ogni morso e sale verso la bocca mentre si mangia. In alto a destra la barra della salute (verde e piena, poi più corta e rossa), con la percentuale sopra, e sotto la barra della temperatura; tolta la mela che ruotava. Scelte mie: le barre accostate al bordo destro e la percentuale rossa sotto il 25%. Non visto: il gioco non disegnava fotogrammi (0 FPS, schermo spento o sessione bloccata). Da giudicare.


[07/11] **"vorrei che vicino al camino la velocità di recupero del calore del personaggio fosse molto più alta. Vorrei anche che mettessi a destra della barra della salute la mela che gira, e accanto a quella della temperatura un piccolo termometro fatto con grafica simile"**. Fatto: davanti al fuoco (entro 1 m, sfumando fino a 2,5 m) il corpo freddo torna normale fino a sei volte più in fretta: da congelato a normale in 10 secondi; oltre il normale si scalda col ritmo dei 34 gradi. A destra della barra della salute la mela che gira (sobbalza quando la percentuale cambia, pulsa sotto il 25%); a destra di quella della temperatura un termometro a cubetti come la mela: bulbo rosso, tubo di vetro rosso fino a metà, tacche e tappo di peltro, che gira più piano. Barre spostate un po' a sinistra per fare posto. Non visto: il gioco non disegnava (0 FPS). Da giudicare.


[07/11] **"distanziamo di più verticalmente le due barre. distanziamole anche dalle loro icone che preferisco a sinistra. Rendiamo entrambe le barre più lunghe"**. Fatto: barre lunghe 54 pixel del carattere invece di 34; la barra della temperatura parte 24 pixel sotto quella della salute (prima 16); mela e termometro a sinistra delle barre, con circa 8 pixel di spazio. Non visto: il gioco non disegnava (0 FPS). Da giudicare.


[07/11] **"il termometro non mi soddisfa. Prova a farlo più inclinato, forse è troppo dritto"**. Fatto: inclinato di circa 35 gradi sullo schermo; gira attorno al proprio asse, quindi resta inclinato sempre allo stesso modo. Non visto: il gioco non disegnava (0 FPS). Da giudicare.


[07/11] **"Ora bisogna creare una mappa. Sarà costituita da una minimappa in alto a sinistra che fa vedere un triangolino al centro e una versione stilizzata del mondo attorno al triangolino. Nella minimappa se ruoto è il mondo stilizzato a ruotare in verso contrario a me. Premendo il tasto M la minimappa diventa una mappa che occupa tutto lo schermo. Permette lo zoom in e lo zoom out con la rotellina e mostra in chiaro le zone esplorate e in nero le parti da esplorare. Mi piace se per queste cose prendi spunto dalla mappa di fallout 3 ma rendere il tutto un po' più pixel art"**. Chiesto: colori del mondo ridotti a pochi toni (scelto dall'utente, invece del verde o viola monocromo alla Pip-Boy). Fatto: minimappa 44×44 pixel grossi (un pixel del carattere ciascuno, 4 m l'uno: circa 90 m attorno), sopra la colonna degli oggetti, che gira con la visuale, con cornice e una N sul bordo dove sta il nord; tasto M per la mappa a tutto schermo col nord in alto, pixel da due, zoom con la rotellina da 2 a 64 m per pixel (si parte da 8), nero dove non si è stati, una barra della scala. Colori: acqua profonda e bassa, spiaggia viola, sabbia del deserto, fieno, prato verde, boschi indaco, rosa o turchesi secondo la famiglia, roccia, neve, sentieri chiari, edifici grigi bordati di scuro; tre ombre di rilievo da nord-ovest. Esplorato: tutto ciò che la minimappa ha mostrato (entro circa 96 m), ricordato nel salvataggio. Scelte mie: con la mappa aperta il personaggio sta fermo e il mondo va avanti (come la borsa); M o Esc la chiudono; la minimappa non ha il nero; il tasto di prova del mezzogiorno passa da M a B. Non visto: il gioco non disegnava (0 FPS). Da giudicare.


[07/11] **"la mappa grande può essere tolta non solo con esc o M ma anche premendo un qualsiasi altro tasto. Vorrei che vedesse un area più grande sbloccata (senza nero). Fai in modo che la mappa in alto a sinistra sia allineata al centro con gli slot dei tools (che si spostano leggermente a destra)"**. Fatto: qualsiasi tasto chiude la mappa grande; l'area esplorata attorno al personaggio passa da 96 a 200 m di raggio; la colonna degli oggetti si sposta di 4 pixel del carattere a destra, col centro sotto il centro della minimappa. Non visto: il gioco non disegnava (0 FPS). Da giudicare.


[07/11] **"qualcosa non va nella mappa. Permetti di vedere il movimento del triangolino nella mappa quando muovo il mouse. I tasti la chiudono"**. Fatto: con la mappa grande aperta il mouse gira la visuale, e il triangolino gira con lei; il personaggio resta fermo e qualsiasi tasto chiude la mappa, come prima. Non visto. Da chiarire: cos'altro non va nella mappa.


[07/11] **"riduci la dimensione della mappa grande in modo da vedere parte del resto della mappa di gioco, e permetti al personaggio di muoversi anche quando c'è la mappa. Quindi lascia che WASD funzionino"**. Fatto: la mappa grande occupa il 62% della larghezza e dell'altezza, al centro, e attorno si vede il gioco con l'interfaccia (la minimappa nascosta); con la mappa aperta ci si muove: WASD, Spazio e Shift non la chiudono, gli altri tasti sì; il clic non colpisce. Non visto. Da giudicare.


[07/11] **"la mappa grande deve essere un po' trasparente, in modo che sia più facile vedere dove mi muovo"**. Fatto: la mappa grande è opaca al 72%, quindi sotto si intravede il gioco; il nero delle zone inesplorate è trasparente allo stesso modo. Non visto. Da giudicare.


[07/11] **"metti gli slot dei tool più in basso per isolare meglio la minimappa. Rendi più grandi termometro e mela ingrandendo anche le barre corrispondenti"**. Fatto: la colonna degli oggetti parte 24 pixel del carattere sotto la minimappa (prima era centrata in altezza: circa 16 pixel più in basso a 1080p ×3 = ~50 px), senza mai uscire dal fondo dello schermo. Mela e termometro da 12 a 18; barre da 54×3 a 70×5, più distanziate (la temperatura a 44 invece di 36). Non visto. Da giudicare.
