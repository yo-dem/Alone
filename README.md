# Alone

Un gioco di esplorazione e sopravvivenza in paesaggi morbidi e sognanti: prati di fieno e verde,
laghi che riflettono il cielo, boschi di colori diversi, una galassia nella notte.
Scritto in C# / .NET 10 con [Silk.NET](https://github.com/dotnet/Silk.NET) (OpenGL 3.3 core).
Gira su Windows, Linux e macOS. Il mondo è generato dal codice a partire da un seme; i modelli 3D
dei personaggi, degli animali e degli attrezzi sono negli `assets` (licenze CC0).

## Il mondo

Un seme genera sempre lo stesso mondo, senza dati salvati. Il terreno è fatto di declivi morbidi,
senza gradini: colline, dune, pianure e isole si raccordano dolcemente. Ci sono cinque biomi che si
sfumano l'uno nell'altro: deserto di sabbia calda, prateria, colline, isole e terre innevate.

- **Boschi di colori diversi**, ognuno di una sola specie: pini, cipressi e giganti indaco, alberi
  rosa fioriti, salici e sfere azzurre turchesi, palme scure sulle spiagge e lungo le rive.
- **Fiori e canne** tra l'erba: margherite, tulipani, campanelle e lupini luminosi, fiori stella.
  Le canne nascono solo sulla riva asciutta.
- **Acqua**: laghi e mari alla stessa quota, con spiagge di sabbia viola. Si cammina nell'acqua bassa;
  al largo si nuota. Shift scende verso il fondale, Spazio riporta in superficie.
- **Giorno e notte** durano 30 minuti in tutto (15 di luce e 15 di notte). Il gioco comincia alle 10 del mattino.
  Di notte la galassia a spirale, il pianeta a falce e le aurore riempiono il cielo.
- **Meteo**: pioggia e neve arrivano a comando e si ritirano piano (vedi i comandi).

## Creature

- **Farfalle** sui prati, a sciami di notte; **pesci** nell'acqua profonda; **uccelli** a stormi
  che volteggiano in cielo, numerosi di giorno e rari di sera.
- **Maiali, conigli e pulcini** in piccoli branchi che vagano sui prati. Si allontanano in fretta
  quando ti avvicini, poi tornano a brucare.
- **Scheletri della notte**: sorgono qua e là a 30–45 m, nei boschi e attorno a te. Vagano senza
  sapere che ci sei, e se ne accorgono solo se ti avvicini stando loro di fronte o se li colpisci.
  Attaccano uno alla volta con la spada, si danno il cambio, e chi è in difficoltà può ritirarsi a
  nascondersi per rigenerarsi.

## Combattimento

- **Clic sinistro con la spada in mano**: tieni premuto e compare la barra della carica (dopo mezzo
  secondo); rilascia per sferrare il colpo. A carica piena parte un colpo forte, che scaglia lo
  scheletro a terra e gli lascia il tempo di rialzarsi. Un colpo leggero lo fa indietreggiare.
- **Un colpo a segno rende più rapido il successivo**, se lo sferri subito.
- **Destro con la spada in mano**: alzi la guardia. Il colpo di chi hai davanti fa metà danno (quello
  forte la rompe). Ma se resti in guardia troppo a lungo, un altro ti gira alle spalle.
- **Il personaggio si gira verso lo scheletro più vicino solo quando sferri il fendente**: nessun
  aggancio continuo, la telecamera resta libera.
- Se la salute finisce, ci si risveglia al punto di partenza.

## Sopravvivenza

- **Salute**: in alto a destra una mela che ruota, con la percentuale accanto. La salute non cala col
  tempo e non si rigenera da sola: si ripristina mangiando la frutta. Le cadute alte fanno male.
- **Frutta**: alcuni alberi portano frutti corallo sotto la chioma, che ondeggiano con le fronde.
  Mirando un frutto con il tasto **E** lo colgi e lo mangi; sull'albero bastano un paio di colpi per
  staccarlo. Ricrescono dopo una decina di minuti.
- **Attrezzi**: in mano puoi tenere la spada, il piccone, l'ascia o l'arco (tasti 1, 2, 3, 4, oppure la
  rotellina). Con l'**arco** tieni premuto il sinistro per tenderlo (la barra mostra la tensione) e
  rilascia per scoccare verso il "+": più è teso, più la freccia va veloce e fa male. Le frecce si
  piantano in terra e negli alberi. L'ascia abbatte gli alberi, il piccone rompe i blocchi, la spada serve a combattere
  e abbatte gli alberi più lentamente. La **lanterna** (tasto F) si tiene nella mano sinistra e fa
  luce attorno a te, anche con un attrezzo in mano.
- **Alberi e blocchi**: rompere un albero richiede qualche colpo; una barra sopra l'albero mostra
  quanto manca. Nel mondo generato non ci sono blocchi costruiti.

## Comandi

| Tasto | Azione |
|---|---|
| Mouse | Guarda intorno |
| Tasto destro tenuto | Visuale libera: il personaggio resta, la telecamera gira attorno a lui. Con la spada in mano il destro alza la guardia |
| E (tasto azione) | Vicino a una porta o al cancelletto di un recinto, guardandoli: li apre o li chiude; vicino a una lanterna, guardandola: la accende o la spegne; vicino all'armadio della torre, guardandolo: lo apre insieme alla borsa, per riporci armi, attrezzi e mele (si chiude con TAB, Esc o di nuovo E) |
| W A S D | Muoviti (il personaggio corre sempre, più veloce a mani nude) |
| W due volte | Scatto, finché tieni premuto W |
| Spazio | Salta (in volo: sali; in acqua: torna in superficie) |
| Shift sinistro | Cammina furtivo, lento e con la visuale bassa (in volo o in acqua: scendi) |
| Clic sinistro | Colpisci con l'attrezzo in mano; con una mela in mano, mangiala; con la spada, tieni premuto per caricare; con l'arco, tieni premuto per tendere e rilascia per scoccare |
| Passare sopra una mela | La raccogli: si unisce alle altre mele, ovunque siano, o finisce nella borsa |
| TAB | Apre e chiude la borsa (il mondo va avanti, il personaggio resta fermo). Clic sinistro: prendi un oggetto, un altro clic lo posa (o lo scambia); clic destro: prendi metà pila, o con un oggetto preso ne lasci uno; clic fuori dalla borsa: getti l'oggetto a terra davanti a te (lo riprendi passandoci sopra) |
| 1 … 5 | Prendi in mano quello che c'è nel posto con quel numero, nella colonna a sinistra (all'inizio spada, arco, ascia, piccone, mano libera) |
| Tasto sinistro | Con l'ascia abbatte gli alberi e con ogni attrezzo spacca sedie, sgabelli, tavoli, botti e barilotti: la legna resta a terra e si raccoglie passandoci sopra |
| Rotellina | Passa da un posto all'altro della colonna, uno scatto alla volta: in su sale, in giù scende |
| F | Accendi o spegni la lanterna nella mano sinistra |
| Ctrl + rotellina | Il gioco parte in prima persona: indietro passa alla telecamera dietro il personaggio, che si avvicina o allontana; oltre lo zoom minimo torna alla prima persona |
| T (tenuto) | Fai scorrere il tempo più veloce |
| R (tenuto) | Fai scorrere il tempo all'indietro, alla stessa velocità di T |
| N | Porta il tempo a mezzanotte (debug) |
| M | Porta il tempo a mezzogiorno (debug) |
| F5 | Stella cadente davanti a te (debug) |
| F6 | Pioggia on/off; premuto due volte di fila, temporale con fulmini |
| F7 | Neve on/off; premuto due volte di fila, bufera |
| F8 | Volo on/off (debug) |
| Esc | Apre il menu e mette in pausa il mondo, l'orologio e le animazioni |
| Frecce o Tab, Invio (menu) | Scegli e attiva le voci del menu. In finestra il mouse resta libero; dopo aver usato un'altra applicazione, un clic sulla finestra riattiva il menu |
| Ctrl+S | Salva una foto dello schermo nella cartella Immagini/Alone |
| F11 o Alt+Invio | Schermo intero o finestra (`ALONE_FULLSCREEN=1` parte a schermo intero) |
| F10 | Sposta il gioco sul monitor successivo |

Nel menu ci sono **Nuova partita** (con un seme a scelta), **Carica partita**, **Grafica**
(sincronizzazione verticale, schermo intero) e **Settings** (salvataggio del mondo).

Con **Salvataggio del mondo** attivo in Settings il gioco salva da solo la salute, ciò che porti e le
modifiche al mondo (frutti colti, alberi abbattuti, mobili spaccati). Se è disattivato, a ogni avvio
riparti da zero, come in una nuova partita.

## Avvio

```
dotnet run -c Release
```

Su Windows il gioco imposta da solo la preferenza "Prestazioni elevate" per la scheda video, così sui
portatili con due schede usa quella dedicata; la prima volta si riavvia da solo per applicarla.

> Il progetto nasce come clone di Minecraft con il nome in codice Mine: la storia completa e le versioni
> precedenti sono nel repository `Mine`.

## Struttura

```
src/
  Program.cs              punto di ingresso (e scelta della scheda video su Windows)
  Game.cs                 finestra, mondo, ciclo, input, salvataggio
  Game.Render.cs          la telecamera e il personaggio di questo fotogramma
  Game.Hud.cs             titolo d'apertura e interfaccia
  Game.Skeletons.cs       scheletri della notte e il combattimento con la spada
  Menu.cs                 il menu (stato e tasti), separato dal gioco
  Interaction.cs          le mani del personaggio: mira, rottura, frutti
  Player.cs               movimento, pendii, nuoto, cadute
  World/                  la simulazione, senza finestra né GPU
    TerrainField.cs       forma del terreno
    GroundMaterials.cs    biomi, colori e copertura del suolo (copia in C# dello shader)
    Footpaths.cs          sentieri naturali e radure antiche, per erba e alberi
    TreeField.cs          alberi, palme, fiori e canne per cella
    Stones.cs             sassi sparsi lungo i sentieri e nel mondo
    Creatures.cs          farfalle, pesci e uccelli
    Pigs.cs, Chickens.cs  maiali, conigli e pulcini in branchi
    Skeletons.cs          scheletri della notte
    SwordSwing.cs         la carica e il colpo della spada
    Weather.cs, DayCycle.cs  pioggia, neve, tempeste; orologio e luci
    Blocks.cs, Debris.cs  blocchi e schegge
    SaveGame.cs           salvataggio
  Rendering/              la grafica, con OpenGL
    WorldScene.cs         costruzione del mondo e passaggi di un fotogramma (WorldScene.Render.cs)
    TerrainRenderer.cs, TerrainShaders.cs  terreno e shader dei materiali
    GrassRenderer.cs, TreeRenderer.cs      erba e alberi, costruiti in background
    WaterRenderer.cs, RippleSim.cs         acqua e onde
    SkyRenderer.cs, CloudNoise.cs          cielo, galassia, nuvole
    SkinnedAnimalRenderer.cs               il personaggio e le sue animazioni
    Hud.cs, IconRenderer.cs                interfaccia e icone
    Screenshot.cs                          foto dello schermo e sequenze di debug
assets/                   modelli e texture (Kenney, Quaternius, KayKit)
docs/engine/              come funziona ogni parte, e le misure
tests/Alone.Checks/       verifiche senza finestra
```

## Verifiche

```
dotnet run --project tests/Alone.Checks
```

Prova senza finestra le regole del gioco: mondo deterministico dal seme, salute, cadute, menu,
salvataggio, raccolta, combattimento e scheletri. La documentazione tecnica per chi lavora al codice
è in `CLAUDE.md` e `docs/engine/`.

## Pubblicare un eseguibile

Eseguibile singolo con il runtime incluso (va compilato su ciascun sistema):

```
dotnet publish -c Release -r win-x64   --self-contained -p:PublishSingleFile=true
dotnet publish -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true
dotnet publish -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true
```
