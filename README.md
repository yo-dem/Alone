# Alone

## Sentieri e combattimento

I sentieri procedurali arrivano a radure vuote: le casette di prova e le rovine sono state rimosse.

**Clic sinistro**: un fendente, ogni volta di un tipo diverso. **Clicca di nuovo durante il colpo**
e, arrivato all'80%, parte subito il colpo seguente.
**Tieni premuto** per mezzo secondo e compare la barra della carica (anche se premi durante un fendente); **rilascia** per
sferrare il colpo. A barra piena (pulsa, in poco più di mezzo secondo) parte un colpo forte, ogni volta di un tipo diverso (dall'alto, orizzontale, rovescio o diagonale): i colpi
forti fanno più danno, scagliano lo scheletro sulla schiena e gli lasciano il tempo di rialzarsi.
I colpi leggeri lo fanno indietreggiare con reazioni diverse. Tenere premuto non produce raffiche.
Un colpo a segno rende più rapido il successivo, se lo sferri subito. La lama lascia una scia di
luce che illumina attorno, e ogni colpo a segno fa sprizzare scintille con un breve lampo.

Il personaggio si gira verso uno scheletro abbastanza vicino solo quando sferri il fendente:
nessun aggancio continuo, la telecamera e il movimento restano liberi. Di notte gli scheletri
sorgono dal terreno qua e là attorno a te, a 30-45 m, e vagano senza sapere che ci sei: se ne
accorgono solo se passi vicino a uno girato verso di te (o se lo colpisci), e allora chiama i suoi.
A volte alzano la guardia (il tuo colpo fa metà danno, quello forte la rompe), a volte schivano
saltando di lato, e a volte ti girano attorno per colpirti di fianco o alle spalle.
Attaccano uno alla volta con la spada, mai insieme, e ogni tanto quello che combatte si fa da parte
e un altro prende il suo posto. Uno in difficoltà
può rompere lo scontro e correre a nascondersi dietro un albero, per rigenerarsi e tornare
all'attacco poco dopo: inseguilo, se vuoi finirlo. Lasciati in pace, guariscono piano. **Spazio** salta. Con la spada in mano il **destro** alza la guardia: il personaggio si piega in avanti,
guardingo, e i colpi dello scheletro che hai davanti non fanno danno (ti spingono solo un poco indietro;
un colpo preso ti spinge indietro di un metro; se ti uccidono cadi a terra, sprofondi come loro e ti
risvegli al punto di partenza), ma se resti in guardia troppo a lungo un altro ti gira alle spalle e
ti colpisce da dietro. Con gli altri attrezzi il destro muove la visuale libera. Cliccando di continuo
parte un flusso di colpi rapidi e assortiti (orizzontale da sinistra a destra, rovescio dall'alto a
destra al basso a sinistra, affondo, diagonale dall'alto), mai due uguali di fila.

## Editor di mappa (branch Editor)

L'editor è un programma a parte: `dotnet run --project editor` (oppure `-- --seed N` per il mondo di
un altro seme, `-- --map file.json` per una mappa precisa). Voli con **WASD** anche col mouse libero e sali con **Spazio**. Tieni il **tasto destro** per guardare e usa **destro + Q/E** per scendere/salire,
**Shift** per andare più veloce. **Destro + rotellina** cambia la velocità della telecamera,
indicata in basso; la rotellina usata durante l'editing non la modifica.

Il pannello a sinistra contiene tre schede:

- **Terreno**: solleva, abbassa, spiana e leviga, con raggio, intensità e sfumatura dei bordi.
  Spiana alla quota del primo clic o a una quota fissa; i preset Bacino e Canale scavano sotto l'acqua.
- **Oggetti**: alberi, fiori, canne, rocce e gruppi di maialini, pulcini o conigli, con anteprime.
  Piazza le piante singolarmente o dipingi macchie uniformi/miste, scegliendo quantità e percentuali.
  Le macchie partono da 8 piante e mantengono spazio anche fra passaggi vicini del pennello.
  Per gli animali regoli numero e raggio di movimento. La rotellina sulla libreria scorre l'elenco.
- **Sentieri**: disegna tenendo premuto il sinistro, con larghezza e sfumatura; la gomma cancella
  anche il sentiero procedurale.

Con **Seleziona / trascina**, clicca un oggetto e trascinalo; **Alt + trascina** cambia la quota.
Scegliendo un oggetto dalla libreria lo vedi già sotto il mouse nel terreno, prima di piazzarlo:
**Alt + rotellina** ingrandisce/rimpicciolisce, **Ctrl + rotellina** ruota, **clic** conferma.
Le stesse combinazioni con la rotellina modificano anche un oggetto già selezionato nella mappa.
In ogni categoria trovi **Cursore**, per liberare la mano e selezionare, e **Gomma**, per cancellare
solo quel tipo di oggetti. Regola il raggio e trascina sul terreno; **Ctrl/Cmd+Z** annulla la passata.
**Esc** annulla il gesto in corso. Puoi anche duplicare, eliminare, ruotare, ridimensionare e scegliere
la partenza. **Ctrl/Cmd+Z** annulla l'intera pennellata, **Ctrl/Cmd+Y** ripristina, **Ctrl/Cmd+S** salva.
**Prova / F5** salva la mappa e avvia il gioco in una finestra a parte, nel mondo della mappa e dalla sua
partenza; la prova non tocca il salvataggio della partita. L'editor resta aperto.

Le mappe vengono salvate automaticamente nella cartella dati dell'applicazione,
`Alone/maps/mappa-<seme>.json`, separatamente dalla partita. Nel gioco, **Esc → Carica mappa** elenca
le mappe di quella cartella e avvia una partita nel mondo di quella scelta. Oltre le zone modificate continua il mondo
procedurale. L'acqua resta alla quota globale di 14,8 m: scavando sotto questa quota compaiono bacini
e canali; non ci sono ancora laghi sopraelevati o corrente dei fiumi.
[Documentazione tecnica dell'editor](docs/engine/editor.md).

---

Un gioco di esplorazione in paesaggi morbidi e sognanti, in C# / .NET 10 con
[Silk.NET](https://github.com/dotnet/Silk.NET) (OpenGL 3.3 core). Gira su Windows, Linux e macOS.
Tutto è generato dal codice: niente file di risorse.

Il mondo è fatto di **strati**: piastrelle piatte di 2×2 m ad altezze multiple di mezzo metro, con pareti
tra un livello e l'altro (un gradino si sale camminando, fino a un metro saltando). La forma è generata
proceduralmente: colline dolci e dune a strati di mezzo blocco (i salti più alti sono rarissimi)
e guglie di roccia surreali, visibili fino a oltre un chilometro, in una palette cosmica viola, indaco
e turchese. Il ciclo giorno/notte (20 minuti) respira tra lunghi crepuscoli dorati, con il sole basso sull'orizzonte, un mezzogiorno breve e luminoso in cui il sole sale alto nel cielo,
e una notte cosmica dominata da un'enorme galassia a spirale dai cinque bracci sfumati, irregolare, con scie di polvere scura, un pianeta gigante a falce, scuro e screpolato di venature luminose, con il bordo acceso di lilla e magenta e due piccole lune accanto, aurore a cortina ciano, blu e magenta che salgono dall'orizzonte, nuvole cupe dai bordi magenta, nebulose, stelle fittissime e, ogni tanto, stelle cadenti che solcano lentamente gran parte del cielo con una lunga scia. La sabbia e i prati scintillano di granelli luminosi.

Nelle zone basse ci sono mari e laghi che riflettono il cielo, galassia compresa, con spiagge di sabbia viola:
nell'acqua bassa pulsano venature di luce ciano bioluminescente, verso la riva arrivano onde che si alzano
nell'acqua bassa e si rompono in creste di schiuma rosa e bianca luminosa, con un bagliore ciano sul fronte,
e sulla superficie brillano scintille come stelle cadute. Vicino alla riva si cammina nell'acqua; al largo è profonda e si **nuota**: ci si muove come in volo ma lentamente, Spazio per salire, Shift per immergersi, e da fermi si torna a galla.
Qua e là, rari, si trovano cristalli giganti viola e ciano su una base di pietra scura e spigolosa, che illuminano ciò che hanno intorno; nell'acqua bassa galleggiano fiori di loto luminosi e tra l'erba spuntano fiori di ogni colore: campanule luminose, margherite pastello, tulipani, lupini dalle punte che brillano, piccoli fiori a stella luminosi e, raccolti in giardini sotto i boschi fitti, fiori nati dalla luce: steli chiari che brillano verso l'alto e si ramificano in grappoli di 3–4 fiori, foglie colorate con venature di luce, petali al neon, semi di luce che fluttuano sopra la corolla e una luce colorata che tinge l'erba intorno (iris viola dalle foglie a spada, papaveri magenta su rosette di foglie, gigli ciano dai petali ripiegati); stelle luminose, campanule e gigli crescono anche sotto i boschi.
Sulle spiagge e lungo le rive dei laghi crescono boschetti di palme scure in controluce, alte e slanciate, medie o basse e tozze, mai uguali tra loro; farfalle
luminose svolazzano sui prati (a sciami di notte), pesci argentati dalle pinne colorate (rosse, viola, gialle, arancioni, ciano, magenta) nuotano nell'acqua più profonda e, tuffandosi, si incontrano banchi di grossi pesci luminosi che nuotano vicino al fondale e stormi di uccelli,
ogni volta diversi per numero e forma, mai regolari (V sbilenche con ritardatari, nuvole che si allungano e si stringono, gruppetti che si separano e si riuniscono, vortici), volteggiano in cielo: tanti di giorno, arrivano da lontano al mattino e se ne vanno al calare della sera, e di sera e di notte se ne vede solo qualcuno.


I prati sono coperti da un tappeto fitto di ciuffi d'erba (più fili da una base comune, aperti a ventaglio, raccolti in gruppetti, con ciuffi bassi che coprono il terreno tra quelli alti) a chiazze di colore (verde acqua, viola, magenta, oro-lilla, azzurro) che ondeggia al vento e brilla in controluce; le rive e l'acqua bassa sono punteggiate di canneti di altezze diverse, dai ciuffi bassi alle canne altissime, con le spighe scure delle tife; in certe zone cresce alta fino alle cosce e, al centro, più alta del personaggio, e il paesaggio è punteggiato
di boschi fitti, con arbusti e alberelli nel sottobosco, fatti di boschetti ognuno di una sola specie, e di alberi isolati in stile fiabesco: querce, cipressi, pini, giganti, salici, alberi rosa, turchesi, fioriti di lilla,
ad ombrello, e alcuni con sfere luminose appese che si accendono di notte.

Il mondo è diviso in biomi, ognuno con i suoi alberi, i suoi fiori e il suo colore d'erba (le chiazze di colore continuano a mescolarsi, ma tendono al tono del bioma), che sfumano l'uno nell'altro ai confini: boschi indaco di pini, cipressi e giganti con iris e lupini, boschi rosa di alberi fioriti con papaveri e tulipani, boschi turchesi di salici e sfere azzurre con gigli e fiori a stella, e deserti di sabbia calda color pesca, con dune alte, alberi secchi e contorti, cespugli spogli e grappoli di cristalli che spuntano dalla sabbia. Tra le colline si aprono tanti laghi, spesso profondi.

Nel cielo galleggiano isole fluttuanti con alberi in cima e cristalli luminosi appesi sotto: in volo
ci puoi atterrare e camminarci sopra. Da poche, rare isole un filo di acqua luminescente scorre fino
al bordo e precipita in sottili rivoli argentati avvolti da una foschia di vapore che, a terra, finiscono
sempre in un ampio bacino luminoso e schiumoso,
con cerchi di luce che si allargano dal punto in cui cade l'acqua e schizzi di goccioline che saltano
e ricadono. Lungo i rivoli si vede l'acqua scorrere, a impulsi di luce che scendono veloci. Le nuvole sono volumetriche, si colorano all'alba e al tramonto
e proiettano ombre in movimento sul paesaggio. Il bloom fa brillare sole, luci e cristalli,
e l'aria è piena di particelle: granelli dorati di giorno,
spore lilla al tramonto, lucciole di notte. Col tasto 6 arriva la pioggia: il cielo si chiude in un indaco profondo, cade una pioggia fitta di fili sottilissimi e argentei, e sull'acqua si aprono cerchi luminosi. Col tasto 5 nevica: il cielo diventa grigio-azzurro, i colori si fanno freddi, cadono fiocchi
lenti e la neve si posa, prima sulle cime e poi sempre più in basso, fino a coprire prati, alberi e colline; quando smette si scioglie piano. Premendo due volte di seguito il 2 arriva un temporale: pioggia fitta
spinta dal vento e fulmini che squarciano il cielo e illuminano tutto; premendo due volte il 3 una bufera di neve, con fiocchi
fitti portati dal vento e una foschia bianca che cancella l'orizzonte.

## Raccogliere e costruire

In giro per il mondo si raccolgono i materiali tenendo premuto il tasto sinistro su ciò che si guarda:
gli alberi e le palme danno legno, i cristalli giganti (rari) cubetti di cristallo: più grande il
cristallo, più cubetti. Sui prati si **estirpa l'erba**: tenendo premuto su un prato l'erba esplode quasi
all'istante e sparisce per sempre in una zona ampia intorno al punto mirato, lasciando dei semi d'erba (un'icona piatta in pixel art).
Con i semi in mano, il tasto destro li lancia in un arco sul terreno mirato senza erba (anche la sabbia),
e tenendolo premuto mentre giri la visuale si semina una striscia: dove cadono l'erba nasce piccola e in
un paio di minuti cresce, e quando è abbastanza alta ci vengono le farfalle. Mentre li colpisci ne schizzano via piccole schegge
cubiche; poi si rompono per sempre, esplodendo in schegge e in cubetti che cadono
intorno e restano a fluttuare ruotando sul terreno finché non ti avvicini: allora volano verso di te e
finiscono nell'inventario (vengono richiamati da qualche metro). A sinistra, in colonna, ci sono 5 caselle (quella in mano ha un alone rosa; se non le usi escono dallo schermo a sinistra, e la rotella, o un cubetto che ti arriva in borsa, le fa rientrare): ogni materiale si accumula nella sua, col suo
contatore, e il cubetto dentro ruota. Quello nella casella scelta con la rotella si vede in mano. Per
ora, per provare le costruzioni, il gioco parte sempre con 100 di legno, pietra e cristallo.

La pietra si scava dalle grandi guglie di roccia: vicino al giocatore (entro 600 m) sono fatte
interamente di blocchi di pietra da 1 m, pieni fino al centro, e si scavano blocco per blocco come
in Minecraft; ciò che si scava resta scavato. Più lontano il terreno le disegna ancora come roccia.

Si costruisce con blocchi da 1 m, come in Minecraft, usando i cubetti raccolti: il tasto sinistro
rompe, il destro posa. Il materiale scelto nell'inventario (legno, pietra, oppure cristallo, che fa
un blocco di vetro viola luminoso che illumina di notte) va sulla faccia del blocco mirato, o sul
terreno mirato. Col tasto Q il blocco cambia forma (intero, lastra da mezzo metro, scala a due gradini, mensola cioè scala capovolta, palo, parete sottile, trave, falda di tetto e il suo angolo:
si vede da quello che hai in mano): la scala sale nella direzione in cui guardi, la lastra contro un
muro va nella metà, alta o bassa, che stai mirando; lastre e scale si salgono camminando. Per togliere un blocco lo si rompe come un albero, e torna
nell'inventario. Sui blocchi si sale saltando, sotto ci si passa, contro un soffitto si batte la
testa. Attorno ai blocchi l'erba e i fiori spariscono, e ricrescono piano quando li si toglie; sotto
un tetto (un blocco sopra la testa) non entrano farfalle, lucciole, pioggia, neve né il bagliore
dei fulmini. Il gioco salva da solo inventario, blocchi, ciò che si è rotto e i cubetti rimasti a
terra.

> Nato come clone di Minecraft con il nome in codice Mine: la storia completa e le versioni precedenti
> sono nel repository `Mine`.

## Sopravvivere

In alto a destra una **mela** che ruota e, accanto, la percentuale di salute: la mela fa un
saltello quando la salute cambia. La salute non cala col
tempo e non torna da sola. Cadere da più di quattro metri fa male, da molto in alto uccide.
Si mangia la **frutta** per curarsi: alcuni alberi a chioma larga, alberelli e arbusti portano
frutti luminosi color corallo sotto la chioma, che ondeggiano con le fronde. Mirando un frutto,
un paio di colpi (tasto sinistro) lo staccano; un colpo breve sul tronco fa cadere quelli
rimasti senza abbattere l'albero. Ricrescono dopo una decina di minuti. Sul ramo Kenney il gattino
non porta niente con sé: vicino a un frutto a terra, il tasto E glielo fa mangiare (il tasto sinistro, tenuto premuto, mena fendenti con la spada o colpi di piccone e d'ascia: l'ascia abbatte gli alberi, il piccone rompe i blocchi dei pinnacoli, e i cubetti raccolti compaiono nelle caselle a sinistra; la lanterna fa luce attorno a chi la porta; la rotellina cambia fra spada, piccone, ascia, lanterna e mani nude, e così i tasti da 1 a 5; tenendo il tasto destro il mouse gira la visuale attorno al personaggio, e rilasciandolo torna dietro) sul posto a morsi, e a frutto finito si recuperano 20 punti di salute (lasciato a metà torna intero e non cura). In futuro anche le erbe
medicinali potranno curare. Se la salute finisce ci si risveglia al punto di partenza. In volo (F, per il debug) le
cadute non fanno danni.

## Avvio

```
dotnet run -c Release
```

Su Windows il gioco imposta da solo la preferenza "Prestazioni elevate" per la scheda video, così sui
portatili con due schede usa quella dedicata; la prima volta si riavvia da solo per applicarla.

## Comandi

| Tasto | Azione |
|---|---|
| Mouse | Guarda intorno |
| W A S D | Muoviti (il personaggio corre sempre; a mani nude più veloce) |
| W due volte | Scatto, finché tieni premuto W |
| Spazio | Salta (in volo: sali) |
| Shift sinistro | Cammina furtivo: lento, visuale bassa (in volo: scendi) |
| Ctrl sinistro | Corri |
| T (tenuto) | Fai scorrere il tempo più veloce |
| R (tenuto) | Fai scorrere il tempo all'indietro alla stessa velocità di T |
| F | Attiva/disattiva il volo |
| Q | Cambia la forma del blocco da posare: intero, lastra, scala, mensola, palo, parete sottile, trave, falda, angolo di falda |
| Click sinistro | Tieni premuto per rompere alberi e palme (legno), cristalli (cubetti di cristallo), le guglie di roccia (pietra) e i blocchi, o per estirpare l'erba (semi d'erba) |
| Click destro | Posa un blocco del materiale in mano (uno per click); con i semi d'erba in mano li semina (tenendo premuto si semina una striscia); con un frutto in mano lo mangia (qualche morso) |
| Esc | Apre il menu e mette il gioco in pausa; torna alla pagina precedente o chiude il menu dalla pagina principale |
| Frecce o Tab, Invio (menu) | Scegli e attiva le voci del menu; in modalità finestra il mouse resta libero. Dopo essere passati a un'altra applicazione, clicca sulla finestra del gioco per tornare a navigare il menu |
| F11 o Alt+Invio | Schermo intero / finestra (per ora il gioco parte in finestra, per il debug; `ALONE_FULLSCREEN=1` lo avvia a schermo intero) |
| F10 | Sposta il gioco sul monitor successivo |
| 1 | Fai partire una stella cadente davanti a te (debug) |
| 2 | Fai iniziare o smettere la pioggia (premuto due volte: temporale con fulmini) |
| 3 | Fai iniziare o smettere la neve (premuto due volte: bufera) |

## Struttura

```
src/
  Program.cs              punto di ingresso
  Game.cs                 finestra, costruzione del mondo, loop, input, salvataggio
  Game.Render.cs          i passaggi di disegno di un fotogramma
  Game.Hud.cs             titolo d'apertura e interfaccia
  Menu.cs                 il menu (stato e tasti), separato dal gioco
  Interaction.cs          le mani del giocatore: mira, raccolta, blocchi, semina, mangiare
  Player.cs               movimento sul terreno, pendii, inerzia, nuoto, cadute
  World/
    Noise.cs              Perlin noise 2D
    TerrainField.cs       forma del terreno: altezza in ogni punto
    DayCycle.cs           orologio e colori di cielo e luce per ogni ora
    Weather.cs            pioggia (tasto 6) e neve (tasto 7), intensità che sale e scende piano, neve che si accumula e si scioglie
    Ground.cs             dove si può camminare: terreno, cime delle isole, blocchi
    Creatures.cs          farfalle, pesci e stormi di uccelli (simulazione)
    TreeField.cs          dove crescono alberi, fiori e cristalli, per bioma; ciò che si rompe sparisce per sempre; collisione con i tronchi
    GroundMaterials.cs    biomi, colore e copertura dell'erba (copia in C# delle funzioni dello shader)
    Inventory.cs          materiali (legno, pietra, cristallo, semi d'erba) e inventario a 8 caselle
    Debris.cs             schegge e cubetti di materiale: volano, rimbalzano, vengono attirati e raccolti
    Blocks.cs             blocchi da costruzione: posa, collisioni, mira, erba tolta e ricresciuta, cosa sta sotto un tetto
    SaveGame.cs           salvataggio (inventario, costruzioni, cose rotte, cubetti a terra)
    Vitals.cs             salute
    Fruits.cs             i frutti sugli alberi: quali, dove, quando ricrescono
  Rendering/
    TerrainRenderer.cs    tessere del terreno con livelli di dettaglio, costruite in background
    TerrainShaders.cs     shader di terreno e oggetti: materiali, luce, ombre, luci, foschia
    ObjectRenderer.cs     modelli procedurali degli oggetti
    GrassRenderer.cs      ciuffi d'erba attorno al giocatore (instancing, costruiti in background)
    TreeModels.cs         modelli procedurali degli alberi, 16 stili (anche secchi) e 4 livelli di dettaglio
    TreeRenderer.cs       disegno degli alberi (instancing per stile e livello di dettaglio)
    SkyRenderer.cs        cielo, sole, pianeta gigante e lune, aurore, stelle, nuvole volumetriche
    CloudNoise.cs         texture di rumore 3D per le nuvole
    PostProcess.cs        buffer HDR, bloom, color grading
    MoteRenderer.cs       particelle magiche: granelli, spore, lucciole
    RainRenderer.cs       pioggia di luce (gocce generate nello shader)
    SnowRenderer.cs       fiocchi di neve (generati nello shader)
    WaterRenderer.cs      mari e laghi (lo shader è in TerrainShaders)
    CreatureRenderer.cs   modelli e animazione delle creature
    IslandRenderer.cs     modelli delle isole fluttuanti
    SeaFloorMap.cs        forma continua del fondale attorno al giocatore, per le onde
    WaterfallRenderer.cs  cascate luminose delle isole e i loro laghetti
    MeshBuilder.cs        costruzione di modelli (oggetti, isole, blocchi)
    ItemMeshes.cs         modelli dei materiali: cubetto di legno, di pietra, di cristallo, semi d'erba, scheggia
    CubeRenderer.cs       disegno di schegge e cubetti (instancing)
    IconRenderer.cs       i cubetti che ruotano nelle caselle dell'inventario
    BlockRenderer.cs      disegno dei blocchi (solo le facce visibili, a pezzi)
    Hud.cs                interfaccia a schermo: font a pixel, caselle, scritte
    IndoorMap.cs          mappa di ciò che sta sotto un tetto, per gli shader (niente lucciole, pioggia, neve, fulmini)
    Screenshot.cs         cattura di un fotogramma in PNG (debug, ALONE_SHOT)
    ShadowMap.cs          mappa delle ombre vista dal sole
    Shader.cs, Crosshair.cs
```

## Verifiche

```
dotnet run --project tests/Alone.Checks
```

prova senza finestra le regole del gioco (mondo deterministico dal seme, inventario, salute,
menu, salvataggio, raccolta e semina). La documentazione tecnica per chi lavora al codice è in
`CLAUDE.md` e `docs/engine/`.

## Pubblicare un eseguibile

Eseguibile singolo con il runtime incluso (va compilato su ciascun sistema):

```
dotnet publish -c Release -r win-x64   --self-contained -p:PublishSingleFile=true
dotnet publish -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true
dotnet publish -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true
```
