# Alone: documento di design

Bozza di lavoro (ottobre 2026), nata da un brainstorming con l'utente. Descrive il gioco che
vogliamo fare con questo motore: le decisioni prese, quelle ancora aperte e l'ordine in cui
costruirlo. Il funzionamento del codice di oggi è in `CLAUDE.md`; qui si parla di dove andare.

## In una frase

Sei solo su un pianeta cosmico, sognante e pericoloso: per restare vivo cerchi cibo, cure e
ripari; esplorando trovi i resti di una tecnologia antica (una nave rotta, poi una mongolfiera)
che riparandola ti porta sempre più lontano, finché ti costruisci un posto dove prosperare. In
seguito, fino a 8 giocatori insieme.

## Pilastri

1. **Atmosfera prima di tutto.** Il mondo è il protagonista: cielo cosmico, crepuscoli lunghi,
   acqua che di notte specchia la galassia, bioluminescenza. Ogni meccanica nuova deve sembrare
   nata da questo mondo (le minacce sono di luce, la difesa è la luce).
2. **Sopravvivenza che conta, ma non che opprime.** Si può morire, e la morte ha un prezzo; i
   bisogni però sono lenti e leggibili, e il gioco non chiede di gestire dieci barre.
3. **La scoperta come motore.** Si va avanti trovando e riparando tecnologia antica: ogni mezzo
   riparato apre una parte nuova del pianeta.
4. **Costruire un posto proprio.** La base è riparo, difesa (luce) e casa; si migliora nel tempo.
5. **Semplice e misurato.** Pochi elementi con molto carattere invece di tanti generici; ogni
   effetto nuovo si misura (le prestazioni contano, vedi `MEMORIA.md`).

## Il mondo (c'è già)

Un solo pianeta procedurale, deterministico dal seme, con cinque biomi graduali (deserto,
prateria, colline, isole, terre innevate), laghi, mare, pinnacoli di roccia di blocchi con vene
di vetro e cristallo, glowstone sui fondali, ciclo giorno/notte di 20 minuti con il crepuscolo
come momento più luminoso, meteo (pioggia, neve, temporali, bufere). Vedi `CLAUDE.md`.

Cosa aggiunge il gioco al mondo:
- **Pericolo leggibile per luogo e ora**: notti più o meno cariche di fantasmi, laghi abitati
  dai serpenti di luce (riconoscibili da un bagliore insolito sotto la superficie), cieli alti
  dove volano le creature alate.
- **Relitti di tecnologia antica** sparsi per il pianeta, il filo della progressione.

## Sopravvivenza

### Bisogni

| Bisogno | Cala con | Si recupera con | Se si esaurisce |
|---|---|---|---|
| **Salute** | colpi delle creature, cadute, freddo estremo | riposo al riparo, fiori luminosi, cibo | si muore |
| **Fame** | il tempo (lentamente), lo sforzo (corsa, nuoto) | frutti, pesci, radici | la salute cala piano |

Due sole barre all'inizio. La sete si può aggiungere in seguito (l'acqua c'è ovunque: forse
non serve). L'HUD le mostra in modo discreto, nello stile dell'inventario (5×7 pixel, rosa).

### Cibo e cure

- **Frutti** sugli alberi e sui cespugli (da raccogliere senza abbattere: un nuovo modo di
  "colpire" un albero), che ricrescono col tempo.
- **Pesci** dei laghi: si pescano (prima versione semplice: avvicinarsi in acqua e prenderli).
- **Fiori luminosi** come medicina: i fiori nati dalla luce (iris, papaveri, gigli) curano.
- In seguito: cucinare vicino a un fuoco, coltivare (i semi e la semina ci sono già).

### Riparo e clima

- **Al coperto** (`Blocks.Indoors`: un blocco sopra) non arrivano pioggia, neve né fulmini.
- **Freddo**: nelle terre innevate, di notte, sotto la pioggia, in acqua. Stare al coperto o
  vicino a una fonte di luce calda (cristallo, fuoco) lo ferma; se dura troppo, toglie salute.
- **Il letto**: dormire al riparo fa passare la notte (se è sicura) e fissa il punto di risveglio.

## La luce come difesa

Le creature sono fatte di luce e la temono, quindi:
- **Zone sicure**: i blocchi di cristallo, la glowstone e i fuochi accesi tengono lontani i
  fantasmi entro un raggio. Il riparo illuminato è la casa.
- **Difesa attiva semplice**: un "lampo" che disperde le creature vicine, consumando cristallo.
  Niente armi complesse all'inizio; in seguito, forse una lancia o una lanterna da brandire.
- La luce costa materiali (cristallo dalle vene dei pinnacoli, glowstone dai fondali), che
  collega difesa, esplorazione e risorse.

## Le creature

Tutte di luce: niente animazioni scheletriche, forme procedurali e trucchi che il motore ha già
(punti luminosi additivi come le lucciole, veli semitrasparenti, corpi a segmenti come i pesci,
stormi come gli uccelli; bloom e foschia fanno metà del lavoro).

### Fantasmi evanescenti (la notte)

- Compaiono al calar della notte, più numerosi lontano dalle luci e nelle notti cariche.
- Figure velate che ondeggiano, si avvicinano piano e colpiscono a contatto (salute −).
- Si dissolvono all'alba, alla luce di un riparo, al lampo di cristallo.
- Avvisano: un brusio, un freddo sullo schermo (vignetta, colori più spenti) quando sono vicini.

### Serpenti di luce (alcuni laghi)

- Solo in certi laghi, più profondi e scuri; di notte più attivi.
- Un corpo lungo a segmenti luminosi che segue una curva, risale dal fondo e morde chi nuota o
  guada (salute −, forse una spinta).
- Si annunciano col bagliore sotto la superficie, che di notte attraversa lo specchio del cielo.

### Creature alate di luce (i cieli)

Prototipo attuale: due grandi aquile sfaccettate, modellate sul riferimento dell'utente, con
corpo bruno, testa e coda chiare, becco adunco e artigli articolati. Il volo ha inerzia, planate
alternate a battiti, gomiti e penne con un lieve ritardo rispetto alle spalle; in atterraggio
frenano e assorbono il contatto, mentre prima di decollare caricano le zampe e aprono le ali.
A terra i piedi restano appoggiati durante il passo e le beccate hanno pause e ritmi diversi.
Alternano volo, atterraggio in spazi aperti, camminata, beccate e osservazione a terra. Se il
giocatore si avvicina smettono di cercare cibo e lo guardano; entro circa 13 m decollano e si
allontanano. Ripartono anche spontaneamente e possono tornare ad atterrare dopo un periodo di
volo. Sono la base visiva e comportamentale del futuro nemico alato; attacchi e danni restano
da collegare alla sopravvivenza descritta nel documento.

- Volano alte, come gli stormi di oggi; puntano chi sta in alto (pinnacoli, colline, e in futuro
  la mongolfiera) e scendono in picchiata a colpire.
- La minaccia naturale del volo: rendono il cielo un luogo da attraversare con cura.

### Animali e creature animate (da valutare)

L'utente vorrebbe anche piccole creature in carne e ossa (polli, topi giganti...), a costo di
più lavoro. Strada proposta, da provare **prima di decidere** se restare su questo motore o
passare a uno esistente (Godot 4 con C# sarebbe la scelta):
- importare modelli animati in **glTF** (`.glb`, con SharpGLTF o Assimp di Silk.NET), con
  animazione scheletrica nel vertex shader, ossa in una texture per disegnarne tante in
  istanza, ombre e luce del mondo dallo shader degli oggetti;
- modelli gratuiti e CC0 già animati (per esempio gli animali low-poly di Quaternius), con i
  colori portati nella palette del mondo;
- per creature semplici, in alternativa, animazione procedurale senza scheletro (come pesci e
  farfalle).

**La prova** (rimandata: prima l'utente vuole consolidare il resto): un pollo da un `.glb` che
cammina, si ferma e becca sul terreno, poi qualche decina, misurandone il costo. Se va liscia
(qualche giorno di lavoro), la strada è questa; se diventa macchinosa, valutare Godot. Opinione
di partenza: restare qui, perché il look (terreno, acqua, cielo) è la parte più difficile da
rifare, mentre animazioni, audio e rete sono pezzi delimitati da aggiungere.

## Morte e risveglio

- Si muore quando la salute finisce.
- Ci si risveglia al proprio letto (o, se non c'è, al punto di partenza), con salute e fame a metà.
- Una parte di ciò che si portava resta dove si è morti, in un mucchietto luminoso da andare a
  riprendere; il resto si conserva. Quanto si perde è da bilanciare.

## Tecnologia antica e mezzi

Il filo della progressione: relitti di una civiltà scomparsa, da trovare, riparare e usare.

### La nave (prima)

- Un relitto su una riva: uno scafo fatto di blocchi (il sistema `Blocks` c'è già) con dei buchi.
- I buchi si vedono nel relitto stesso (parti mancanti, segni nel legno o nel metallo antico) e
  si riempiono con i materiali giusti: vetro per gli oblò, cristallo per il cuore del motore,
  pietra e legno per lo scafo. Niente anteprime o evidenziazioni artificiali (preferenza
  dell'utente): il relitto deve parlare da solo.
- Riparata, si guida sull'acqua (le onde, il moto ondoso e la scia ci sono già); porta oltre il
  mare, verso altre isole e altri relitti.

### La mongolfiera (poi)

- Qualcosa che vola, lento e contemplativo: si sale col calore (cristallo o fuoco), si va dove
  porta il vento, si scende con cura.
- Apre le zone alte e lontane, e incontra le creature alate.

### Oltre

Altri relitti, altre tecnologie: ogni capitolo un mezzo o un congegno, ogni mezzo una parte
nuova del pianeta. Da definire strada facendo.

## Un posto dove prosperare

La base: ripari di blocchi, luci che la difendono, un letto, in seguito un orto (la semina c'è
già), un fuoco per cucinare, dove riporre i materiali (un baule: l'inventario è di 8 caselle).
Prosperare significa che la notte fa meno paura e che il mondo intorno cambia grazie a te.

## Multiplayer (fino a 8 giocatori)

Cooperativa: un giocatore ospita la partita (fa da server), gli altri si collegano.

- **Il mondo non si trasmette**: è deterministico dal seme, ognuno lo genera uguale. Si
  scambiano solo i cambiamenti, gli stessi che il salvataggio già registra (blocchi, scavato,
  erba strappata e piantata, cose raccolte, canne piantate, materiali a terra).
- **Il server decide** salute, fame, creature, meteo e ora del giorno; i giocatori mandano le
  proprie azioni e ricevono lo stato.
- **Gli altri giocatori** si vedono come figure luminose stilizzate, coerenti con le creature e
  senza animazioni pesanti.
- **Il costo nascosto**: con 8 giocatori sparsi, il mondo va generato intorno a ognuno
  (terreno, erba, alberi): sul server la simulazione deve funzionare anche senza disegnare.

Da preparare **subito**, anche se la rete viene alla fine:
- tenere la simulazione (mondo, giocatore, creature, oggetti) separata dal disegno e dagli input;
- far passare ogni cambiamento del mondo da un unico punto (come già accade per lo più in
  `Blocks` e `TreeField`), così che diventi un messaggio di rete;
- nessuno stato importante nei renderer.

## Audio

Indispensabile, soprattutto con creature che attaccano al buio. Prima versione: vento, acqua
(riva, nuoto), passi per terreno, pioggia e tuono, i suoni della raccolta e della semina, un
brusio per i fantasmi, una musica d'ambiente lieve che cambia col giorno e la notte. Va scelta
una libreria portabile (Windows, Linux, macOS), per esempio OpenAL tramite Silk.NET.

## Tappe

Ognuna giocabile, ognuna con un commit e una misura.

1. **Bisogni di base.** Salute e fame (stato del giocatore, HUD), cibo (frutti sugli alberi e
   sui cespugli, pesci), cura (fiori luminosi), morte e risveglio.
   Tocca: `Player`, `Game` (HUD, raccolta), `TreeField`/`TreeModels` (frutti), `Creatures` (pesca),
   `SaveGame` (stato del giocatore).
2. **La notte e i fantasmi.** Le prime creature, la luce come difesa (raggio delle luci, lampo di
   cristallo), il riparo illuminato, il letto.
   Tocca: nuova classe per le creature ostili (simulazione separata dal disegno), un renderer
   additivo come `MoteRenderer`, `Blocks.Lights`/`Indoors`.
3. **Audio di base.** Libreria, suoni d'ambiente, eventi.
4. **Laghi e serpenti di luce.** Quali laghi (`TerrainField.LakeIn`), il corpo a segmenti, il morso.
5. **Il primo relitto: la nave.** Il relitto di blocchi, i buchi e i materiali, la guida sull'acqua.
6. **Creature alate, poi la mongolfiera.**
7. **Basi per la rete, poi la cooperativa fino a 8.** Separazione simulazione/disegno, messaggi
   per i cambiamenti del mondo, server ospitato da un giocatore, figure luminose degli altri.

L'ordine si può cambiare: per provare presto la sensazione delle notti, i fantasmi possono
venire alla tappa 1 con una salute minima.

## Questioni aperte

- Quanto si perde morendo, e quanto dura la notte rispetto al giorno ora che è pericolosa.
- La sete: serve o basta la fame?
- Il clima: quanto pesa il freddo, e se il caldo del deserto fa qualcosa.
- Il "lampo" di cristallo: unica difesa attiva o anche un attrezzo da brandire?
- Come si trovano i relitti: visibili da lontano (una luce, una sagoma), indizi, o esplorando.
- Il materiale dello scafo antico: i materiali di oggi o uno nuovo (metallo antico, da trovare).
- Il multiplayer: in LAN, via internet con un indirizzo, o con un servizio di incontro.
- Animali animati da modelli glTF qui, o passare a Godot: decide la prova del pollo (vedi Le creature).
