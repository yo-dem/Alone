# Alone: documento di design

Bozza di lavoro, riscritta il 4 novembre 2026 dopo un brainstorming con l'utente (la prima versione,
di ottobre, parlava di fantasmi di luce, di una base costruita dal giocatore e di uno scafo a
blocchi: superata). Descrive il gioco che vogliamo fare con questo motore: le decisioni prese,
quelle ancora aperte e una proposta d'ordine. Il funzionamento del codice di oggi è in `CLAUDE.md`;
qui si parla di dove andare.

## In una frase

Sei solo su un continente smisurato circondato dall'oceano. All'orizzonte, di notte, arde un
bagliore rosso: un villaggio fortificato con le mura in fiamme, pieno di nemici. Esplori, ripari,
raccogli minerali sugli isolotti, ti fai forte, ripari una barca e poi una grande nave (o
un'antica locomotiva), e alla fine conquisti il villaggio e attivi l'ultima macchina:
un'intelligenza artificiale che ti rivela di essere il mondo.

## Pilastri

1. **Atmosfera prima di tutto.** Il mondo è il protagonista: cielo cosmico, crepuscoli lunghi,
   acqua che di notte specchia la galassia.
2. **Uno scopo che un mondo aperto non fa perdere.** La meta si vede sempre (il bagliore); gli
   ostacoli sono il mondo stesso (mare, fiumi, notte), non enigmi messi in un punto; ciò che serve
   esiste in molte copie; la storia segue il giocatore, non la geografia.
3. **Esplorare luoghi, trovarci storie e oggetti.** Nessuna costruzione del giocatore nel mondo: si
   ripara ciò che esiste (ponti, mezzi), non si costruisce.
4. **Le cose del mondo servono.** Letti, sedie, bauli, fornaci: ciò che si trova nelle case si usa.
5. **Semplice e misurato.** Pochi elementi con molto carattere; ogni effetto nuovo si misura.

## Perché un mondo aperto non fa perdere lo scopo

Il problema posto dall'utente: in un mondo aperto un enigma o un ostacolo messo in un punto si può
mancare esplorando altrove. Le risposte decise:
- **La meta è sempre visibile**: il bagliore rosso del villaggio finale (vedi sotto).
- **Ostacoli del mondo, non messi a mano**: il mare, i fiumi, le notti; si incontrano ovunque si vada.
- **Ridondanza**: relitti, fornaci, ponti, miniere esistono in molte copie; ne basta una.
- **Storia in ordine di scoperta**: la prima torre in cui entri, qualunque sia, contiene il primo
  frammento; la seconda il secondo. Si salva a che punto è il giocatore (è un suo cambiamento: il
  mondo resta deterministico dal seme).

## Il mondo

- **Un continente finito di circa 30 km di diametro** (di corsa circa 80 minuti da costa a costa; con
  le regole di oggi circa 700 torri). Deve sembrare smisurato: chi è distratto può crederlo infinito.
- **Oltre la costa l'oceano**, senza fine, con **isolotti procedurali sparsi** sempre più radi
  allontanandosi: la periferia, lontana dal centro degli eventi.
- I cinque biomi di oggi, disposti sul continente in modo pensato (sempre dal seme): per esempio
  montagne e neve da una parte, deserto da un'altra, arcipelago lungo le coste. Da definire.
- **Fiumi** che scendono dalle montagne al mare, per dare un senso ai ponti (oggi non ce ne sono:
  è un lavoro sul terreno da valutare; in alternativa gole).
- **La partenza è casuale**: sulla costa o su un'isola, sempre con un villaggio acceso vicino (come
  oggi La Torre e il suo borgo), e a una distanza minima dalla meta (circa 10 km, numero mio).
- Tecnica: una "maschera del continente" (distanza dal centro deformata dal rumore) che fa affondare
  il terreno nell'oceano. Tocca `TerrainField` e i materiali del terreno col loro gemello GLSL.

## La meta: il villaggio infuocato

- **Un villaggio più grande degli altri, con mura alte, le cime delle mura in fiamme**, che brulica
  di nemici. Sta oltre il mare: ci si arriva con la grande nave (o con la locomotiva).
- **Le fiamme sono il bagliore rosso**: di notte una luce rossa all'orizzonte e il suo riflesso sotto
  le nuvole (si vede anche dietro una montagna, così si sa la direzione); di giorno appena
  percettibile. Dalle cime si vede meglio. Viaggiare di notte per seguirlo costa rischi.
- Bisogna **sterminare i nemici** per attivare l'ultima macchina, e si può solo con una forza
  altissima.
- **L'ultima macchina** è un'enorme intelligenza artificiale che rivela di essere il mondo, e lo
  dimostra dando al giocatore capacità nuove, ancora da pensare (pista: poteri sul mondo stesso, il
  tempo, il giorno e la notte, il terreno, il cielo).

## Materiali e riparazioni

- **Si dà il materiale alla cosa**: ci si avvicina con la legna a un ponte rotto, si preme E, e il
  ponte la prende e si sistema un po'. Prima idea tecnica: un solo ponte intero generato, con le
  assi che mancano in un ordine fisso dal seme; ogni carico ne rimette alcune.
- **Legna** dagli alberi (c'è già), **pietra** col piccone; **cristalli, vetro, ferro e altri
  minerali rari** quasi solo sugli isolotti, che sono **miniere**: servono alle macchine e alle
  corazze. Gli isolotti vicini si raggiungono a nuoto, i lontani (più ricchi) con la barca.

## I mezzi

1. **La barca**: il primo. Porta agli isolotti e ai minerali.
2. **La grande nave**, da pilotare: porta alla meta.
3. **La locomotiva**: la strada alternativa, su un antico sistema di ferrovie da riattivare (anche
   ponti ferroviari da riparare). La mongolfiera è stata tolta (4 novembre).

Ognuno si trova rotto e si ripara coi materiali; ognuno è quasi un gioco a sé (modello, stati di
riparazione, controlli): si fanno uno alla volta.

## Le creature

- **Scheletri**: creature esterne, vivono presso le strade (ci sono già, con spada e colpi caricati).
- **Di notte zombie e altre creature terribili** che si nascondono nel buio e danno la caccia al
  giocatore, **a meno che non sia in casa**. Il codice dei camminatori notturni (`World/Walkers.cs`,
  spento dall'8 ottobre) è una base per inseguire e colpire; i modelli vanno rifatti.
- Il villaggio finale è pieno di nemici.
- Animali della prateria (maiali, conigli, pulcini) e uccelli, pesci, farfalle ci sono già.

## Forza, esperienza e corazze

- La forza cresce **combattendo** (esperienza) e con le **corazze** forgiate nelle **fornaci** che si
  trovano nel mondo, coi minerali degli isolotti.
- Il combattimento resta semplice (niente combo né schivate, vedi `MEMORIA.md`): conta la forza.
- Proposta mia, da decidere: niente barre o numeri a schermo; la forza si vede sul personaggio (le
  corazze addosso) e nei nemici che cadono con meno colpi; al massimo un numero nella borsa.
- Proposta mia, da decidere: il pericolo cresce avvicinandosi alla meta (avamposti, torri occupate),
  così chi vuole farsi forte sa dove andare.

## Le cose del mondo che si usano

- **Letto**: dormire in casa fa passare la notte e fissa il punto di risveglio.
- **Sedia**: sedersi fa scorrere il tempo più in fretta (aspettare l'alba, la fine della pioggia).
- **Tavolo**: ci si leggono i frammenti di storia trovati.
- **Bauli e armadi**: ci si lascia la roba.
- **Focolare** delle case: cuocere la carne della caccia (oggi la salute torna solo coi frutti).
- **Fornaci**: le corazze.

## Sopravvivenza (c'è in forma minima)

Salute con la mela e la percentuale in alto a destra; si perde con colpi, cadute e temperatura (fuori
da 20-28 gradi, mostrata accanto alla mela; 4 novembre), si recupera coi frutti; non cala col tempo né si rigenera da sola. Morendo si lascia a terra parte di ciò che si ha
e ci si risveglia alla partenza (col letto: al letto).

## Audio

Indispensabile, soprattutto con creature che cacciano al buio. Vento, acqua, passi, pioggia e
tuono, torce, una musica lieve che cambia col giorno e la notte. Libreria portabile: OpenAL tramite
Silk.NET.

## Multiplayer (fino a 8, in fondo)

Cooperativa con un giocatore che ospita. Il mondo non si trasmette (è deterministico dal seme): si
scambiano solo i cambiamenti, gli stessi del salvataggio; il server decide salute, creature, meteo e
ora. Da rispettare già ora: simulazione separata dal disegno e dagli input, ogni cambiamento del
mondo da un unico punto, nessuno stato nei renderer.

## Ordine proposto (da confermare)

1. Mobili che si usano: letto, sedia, bauli.
2. Il continente finito, l'oceano, gli isolotti.
3. Il villaggio infuocato e il suo bagliore (prima solo da lontano).
4. Materiali e riparazioni: minerali sugli isolotti, un primo ponte di prova.
5. La barca.
6. Le notti pericolose (zombie e altre creature; al sicuro in casa).
7. Forza, esperienza, fornaci e corazze.
8. La storia in ordine di scoperta.
9. La grande nave.
10. Il villaggio finale e l'intelligenza artificiale.
11. La locomotiva.

Audio quando serve alle notti; multiplayer alla fine.

## Questioni aperte

Idee nuove sul gameplay, non ancora decise (8 novembre 2026): `BRAINSTORMING.md`.

- Le capacità che l'intelligenza artificiale dà al giocatore.
- Fiumi o gole per i ponti, e quanto costano sul terreno.
- Come si vede la forza; dove si combatte per farsi esperienza.
- Quali creature di notte oltre agli zombie; cosa conta come "in casa" (porta chiusa?).
- Il ruolo delle torce e dei villaggi accesi ora che le notti cacciano.
- La storia: chi abitava i borghi, cosa raccontano i frammenti.
- Quanto si perde morendo.
- Serpenti nei laghi e creature alate (dalla prima versione): non ridiscussi.
