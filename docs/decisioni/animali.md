# Animali e creature del giorno

Cronaca delle richieste e dei giudizi dell'utente. In ordine di scrittura, non sempre di data; `[gg/10]` è il giorno di ottobre 2026. Una voce può superare quelle prima: conta l'ultima.

- [21/10] Poi: **i maialini si possono colpire con le frecce: la freccia resta conficcata e il maiale fugge più lontano del
  solito**. Fatto: la freccia segue il maialino finché non la si raccoglie passandogli vicino; fuga di 14-20 m nella
  direzione del tiro (di solito 3-5 m). Solo i maialini, non conigli e pulcini (scelta mia). Non visto in gioco. Da giudicare.
- [22/10] Giudizio: **"non va bene. Nel maialino lasciala normale e a terra deve essere tutta più grossa e non solo più lunga"**.
  Fatto: nel maialino dimensione normale; a terra (e negli alberi, scelta mia) 1,6 più lunga e 2,8 più spessa, attorno
  alla punta. Non visto in gioco. Da giudicare.
- [22/10] Giudizio: **"quasi perfetto"**; bug: avvicinandosi al maialino per raccogliere la freccia, questa diventava di colpo
  enorme sul maialino. Causa: raccolta, era disegnata con le misure da terra e restava agganciata al maialino fino a 2 s.
  Corretto: lascia subito il maialino verso la faretra, con la sua dimensione normale (verifica che riproduce il caso).
- [24/10] Poi: **ai conigli quello che è stato fatto per il maialino** (freccia conficcata nei punti stabiliti, fuga lontana
  imbizzarrita, freccia che segue il corpo, raccolta passandoci vicino) e **via le galline dal mondo per ora, codice
  lasciato** (sono i pulcini: il pollo kraft era già spento). Fatto: stesso codice per i due (il corpo del coniglio è
  lo stesso cubo del maialino, misurato); pulcini spenti con `WorldScene.ChicksOn`. Solo nelle verifiche, non visto in gioco. Da giudicare.
- [24/10] Poi, sulle impronte: **quelle del personaggio "non sembrano conseguenza dei miei passi, sembra un pattern che mi si disegna
  sotto"** (verificato: nascevano a distanza percorsa, al centro del corpo, non dai piedi); **orme tonde per tutti**; **orme anche
  per gli scheletri**. Fatto: personaggio e scheletri lasciano l'orma dove si posa davvero il piede del modello (quando
  l'appoggio passa all'altro piede, mai da fermi); maialini e conigli restano a passo (i loro modelli non hanno ossa leggibili),
  tutte tonde. Visto in uno screenshot: orme degli scheletri in fiamme che corrono sulla neve. La camminata del personaggio non
  vista in gioco (usa lo stesso codice). Da giudicare.
- [10/10] 10 ottobre 2026: **"i maialini restano"**, e più avanti il mondo si potrà popolare con altri animali dello
  stesso pacchetto Kenney Cube Pets ("ma lo facciamo dopo": non farlo senza richiesta). L'utente guarda le
  foto ufficiali dei pacchetti e nota le differenze (la benda dell'incappucciato mancava perché avevo preso
  la versione 1.0 da GitHub): scaricare sempre l'ultima versione dalla pagina dell'autore.

- [12/10] 12 ottobre 2026: ha chiesto l'elenco degli altri animali del pacchetto Kenney Cube Pets per **sostituire i
  polli con animali "a tema"** (quindi il gallo kraft, fin qui il suo preferito, è destinato a uscire: non
  ancora deciso con cosa). Intanto ha voluto **mucche a gruppi che vagano come i maiali, più grosse**, e
  **"per prova" qualche giraffa**. Fatto, da giudicare; i polli sono ancora al loro posto.
  Viste, le ha fatte togliere subito: **via mucche e giraffe, dentro i conigli**; e **via il pollo kraft
  ("eventualmente lo rimettiamo": il codice resta, torna con `ALONE_KRAFT=1`), al suo posto covate di
  pulcini**. Non riproporre mucche e giraffe. Conigli e pulcini fatti, da giudicare.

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
- Polli: reagire alla vicinanza con un breve spostamento di pochi metri, poi tornare calmi;
  evitare fughe prolungate, svolte frequenti e dispersione esagerata. Nessuna pausa obbligata mentre
  vengono inseguiti: rallentare in base alla sicurezza, osservare chi si avvicina e reagire subito
  a una nuova minaccia. Tempi e reazioni individuali, senza arresti sincronizzati.
  Quando osservano il giocatore, mettersi di tre quarti o di fianco per guardarlo con un occhio;
  sguardi frontali solo raramente.
- [15/12] **"creiamo un nuovo branch che chiamiamo master. In questo branch dobbiamo sfoltire. Elimina tutto il codice non utilizzato. comprese le galline che eventualmente recupereremo dagli altri branches. Dove vedi codice irraggiungibile eliminalo. Elimina anche gli scheletri a guardia del castello e tutta la logica ad essi associata (dialoghi ecc) verifica il motivo per cui lo startup dell'applicativo impiega a volte anche 10 secondi..."** Tolti dal codice (ramo `master`; restano su `main_line`): il gallo e le galline kraft, i pulcini, la volpe e i camminatori della notte, con modelli e verifiche. L'erba non si piega più per le galline (la spinta del giocatore è la stessa). Restano maiali e conigli. Da giudicare.
