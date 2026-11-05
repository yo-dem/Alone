# Memoria per Claude

Solo ciò che serve in ogni sessione e non si ricava dal codice. Il funzionamento è in CLAUDE.md e
`docs/engine/`. **Questo file deve restare sotto 8 KB** (viene letto a ogni sessione).

## Cronaca delle decisioni: `docs/decisioni/`

Tutte le richieste, i giudizi e i tentativi, per area. Non vengono caricati da soli.
**Prima di toccare qualcosa che l'utente ha già visto, leggere il file della sua area**: contiene
ciò che ha rifiutato e perché. Una voce può superare le precedenti: conta l'ultima.

`scheletri` (e spada), `arco`, `torri`, `attrezzi-e-blocchi`, `inventario-e-hud`,
`personaggio-e-visuale`, `paesaggio-e-cielo`, `sentieri`, `animali`, `architettura-e-villaggi`, `varie`.

Ogni richiesta o giudizio va in fondo al file dell'area, con `[gg/mm]`, nello stile delle altre voci
(richiesta in grassetto, cosa è stato fatto, numeri e scelte mie, cosa non è stato visto, "Da giudicare").
Qui si aggiunge una riga solo se è una regola permanente.

## Come lavorare con l'utente

- **Rispondere sempre in italiano.** Anche stringhe di gioco e README; codice, commenti e CLAUDE.md in inglese.
- **Commit alla fine di ogni lavoro, senza chiedere. Mai push** (salvo richiesta esplicita per quella
  volta). Messaggi in italiano, nello stile della storia, con la riga `Co-Authored-By`.
- Altri pushano sullo stesso ramo: prima di iniziare `git fetch` e, se il remoto è avanti,
  `git pull --rebase`. Sui commit non propri si lavora sopra senza toccarli.
- Prima di dire che qualcosa funziona, verificarlo con screenshot o misure; dire chiaramente ciò che
  non si è potuto provare (animazioni, input del giocatore).
- Soluzioni semplici: ciò che diventa "macchinoso" viene fatto togliere. Proporre, non complicare.
- Non aggiungere cose non chieste. Se una richiesta non è chiara, fare domande. Pensare da sé a dove
  una cosa non ha senso (niente erba nella pietra o davanti a una porta).
- Dare riscontri durante il lavoro e dire cosa sembra poco bello o utile: collaborare.
- A "come possiamo fare?" si risponde con un piano e si chiede conferma prima di azioni grosse o
  verso l'esterno. Rifattorizzazioni grosse: chiedere sempre.
- Le scelte del giocatore vanno nel menu, non in variabili d'ambiente.
- Usare i pezzi dei modelli esistenti prima di costruirne di finti. Pose e gesti ben visibili da dietro,
  non accennati. Pacchetti: sempre licenza libera, ultima versione dalla pagina dell'autore.
- CLAUDE.md resta corto: niente cronaca dei tentativi. Misure passate in `docs/engine/verification.md`.

## Verifiche e misure

- Prima di ogni commit: `dotnet build` e `dotnet run --project tests/Alone.Checks`. Dopo aver toccato i
  materiali del terreno: `ALONE_SAVE=none ALONE_CHECK=groundmap dotnet bin/Debug/net10.0/Alone.dll`.
- Lanciare il gioco sempre con un limite di tempo, così un blocco non resta appeso. **Fino a 5 avvii per
  sessione di modifica**, ognuno motivato (l'utente può concederne di più per quella sessione); questa
  regola prevale sui confronti con più lanci.
- **Mai lanciare il gioco o build mentre l'utente potrebbe star giocando**: due istanze dimezzano gli FPS e,
  con `Alone.exe` aperto, la compilazione normale fallisce. In quel caso:
  `dotnet build tests/Alone.Checks -o <cartella> -p:UseAppHost=false`. Avvisare prima di misurare.
- **Le prestazioni sono il centro di ogni verifica**: confronto prima/dopo in Release sulle stesse viste
  (partenza, bosco, lago, riva, menu), col commit precedente in un `git worktree`, numeri all'utente.
  L'acqua è il punto delicato. Misurare con `ALONE_FPS_LOG=1 ALONE_NO_VSYNC=1`, confrontando con
  `ALONE_SKIP=water`; `ALONE_GPU_PROFILE=1` su Apple è poco affidabile.
- Viste di prova: lago `ALONE_POS=-673,-188 ALONE_HEIGHT=35 ALONE_PITCH=-0.3 ALONE_YAW=0`; riva
  `ALONE_POS=-716,-258 ALONE_HEIGHT=4 ALONE_YAW=4.15 ALONE_PITCH=-0.45`; partenza senza posizione
  (`ALONE_HEIGHT=6 ALONE_PITCH=-0.45` mostra la riva). `ALONE_HEIGHT` conta dal terreno.
- Per capire dove uno shader agisce: colorare i pixel di rosso/verde, fotografare, ripristinare il file.
- Su Windows, Smart App Control può bloccare `Alone.dll`: disattivarlo è una decisione dell'utente.
- Prima di misurare o cercare un calo di FPS sul portatile: caricabatteria collegato (a batteria Battery Boost tiene circa 60 FPS).

## Da non riproporre

- **Combattimento**: duello complesso (combo, schivata e tempi del giocatore), aggancio continuo della
  telecamera, parola FORZA o percentuali sulla barra (solo la barra), incandescenza o carbonizzazione
  degli scheletri al sole. Scheletri: incontro raro, vicino a strutture; niente proposte per riempire le notti.
- **Arco**: frecce incendiate, scie o luci di fuoco, frecce luminose, colori diversi fra frecce, numero sul
  mirino, arco a piatto in prima persona.
- **Blocchi**: muri trasparenti o tagliati, faccia illuminata, prima persona automatica (nelle strutture e col piccone), blocchi e pinnacoli nel mondo.
- **Personaggio**: altezza 1,25 m approvata, non cambiarla; sempre opaco; niente scelta del personaggio. Visuale: prima persona predefinita finché non ci sarà un nostro modello 3D con lo stesso scheletro e le stesse animazioni, poi di nuovo terza (`Game.EyesFirst`); Ctrl + rotellina per cambiare, niente tasto V né menu.
- **Mobili**: non si spostano (provato e tolto il 31/10).
- **Architetture**: niente Minecraft, blocchi, moduli o "costruibile dal giocatore" nelle costruzioni del
  mondo; si esplorano soltanto. Regola per ogni architettura: pietra grigia (muschio solo nelle fughe), niente
  mosaico di colori, niente spigoli verticali vivi, niente perfettamente dritto; muri diroccati a blocchi,
  non a cima ondulata. Niente scala interna con botola, niente detriti sul pavimento. Pacchetto Kenney
  Mini Dungeon rifiutato. Blender non per la torre intera.
- **Sentieri**: sassolini dipinti, foto di texture, marrone o scuro, ciuffi di confine, erba sul sentiero,
  cespugli, sentieri che finiscono nel nulla o nell'acqua, reticolo visibile, instradamento su griglia;
  nei borghi lastre, ciottoli, muschio, fughe verdi, macchie a leopardo, lastricato a ventaglio dentro le mura (3/11).
  Non cambiare la larghezza (circa 5 m, irregolare) senza richiesta.
- **Mondo**: isole volanti, cascate, onde frangenti, cristalli giganti, oggetti da raccogliere rimossi, fiori
  nati dalla luce, chiome a cubetti, mela tonda (resta a cubetti), mucche e giraffe, macchie d'erba
  turchese, rosa, viola o blu ("per il momento"), terreno ed erba arancioni, ombre dei singoli fili d'erba,
  texture di rumore fini ("reticolato"), camminatori senza richiesta.
- **Interfaccia**: file di mele, vassoi agli angoli, barra della salute, suggerimenti a schermo, anteprima
  del blocco da piazzare. Intro: niente lettere che si svuotano, zoom nella O, blocchetti, spessore 3D.

## Approvati: non ritoccarli

Campanelle luminose e lupini; erba, canne e fiori al passaggio; gradini; salto (tre passetti e cambio gamba);
visuale verso il cielo; telecamera immune ai cambi di livello; lanterna e piccone in prima persona; movimento
del piccone in terza persona; posizione della spada in guardia; trama a fili di fieno sul terreno; gallo
origami kraft (modello preferito, spento ma non stravolgerlo). Semina e strappo dell'erba (`Blocks.Plant`,
`TearUp`, `CanPlant`, `Planted`, `TornGrass`, `PlantedGrass`): codice da non rimuovere, servirà.

## Mondo: gusti stabili

Sole: alba alle 5, tramonto alle 19; cielo azzurro di giorno, colori saturi ad alba e tramonto, notte intensa.
Prato: fieno circa 60%, verde oliva circa 40%, smorzati; erba e suolo con la stessa palette. Pioggia rara, mai
nella neve, rarissima nel deserto. Fiori bassi sotto il ginocchio. Menu: mondo in pausa e puntatore libero.
Regola del mondo procedurale: ogni cosa viva segue il clima di quota (`TerrainField.Cool`). Le torri sono tutte
diverse tra loro e hanno sempre almeno letto e lampada. Direzione del gioco: trovare luoghi, esplorarli, trovarci
storie e oggetti; nessuna costruzione del giocatore nel mondo.

## Storia

`yo-dem/Mine` conserva la storia e i rami precedenti; questo repository (`yo-dem/Alone`, privato) parte dal
2 ottobre 2026. I salvataggi vecchi non contano.
