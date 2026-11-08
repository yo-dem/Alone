# Alone: brainstorming sul gameplay

Raccolta di idee dell'8 novembre 2026, su richiesta dell'utente ("che tipo di gameplay ti aspetti
dal gioco? Cerchiamo anche cose nuove"). Nessuna è decisa: sono possibilità da scegliere. Ciò che
viene approvato passa in `DESIGN.md` e nel file dell'area in `docs/decisioni/`.

## Il gioco oggi, come lo si gioca

Ci si sveglia sotto La Torre, si prendono gli attrezzi dall'armadio, si segue un sentiero verso
un'altra torre, si mangiano mele, si sta attenti al freddo di notte e in quota, si accendono camini,
si dorme nei letti, ogni tanto si affronta uno scheletro con la spada o l'arco.

Punti forti: l'atmosfera; le case che si usano (porte, camini, bauli, letto) danno già il senso di
abitare il mondo.

Buchi:
1. **Manca un motivo per andare alla prossima torre** oltre la curiosità: le torri sono diverse,
   ma dentro c'è sempre la stessa cosa.
2. **Quasi niente ha conseguenze**: accendere una fiaccola, abbattere un albero, uccidere uno
   scheletro non cambia il rapporto col mondo.
3. **La notte è solo più fredda e più buia**, non diversa (il bagliore rosso e le creature notturne
   sono in `DESIGN.md` ma non ancora nel gioco).

## Idee nuove

### 1. La luce ha un prezzo (preferita)
La lanterna e le torce fanno vedere, ma fanno anche essere visti: di notte le creature sono
attirate da chi porta luce. Spenta, col passo furtivo (Shift, c'è già), si passa inosservati ma
quasi ciechi. F diventa una scelta continua, non un interruttore. Costo basso: i pezzi ci sono.

### 2. Accendere il mondo
Una torre con le fiaccole e il camino accesi diventa un rifugio: le creature notturne non si
avvicinano. Di notte, dall'alto, si vedono i propri punti accesi sparsi nel paesaggio, contro il
bagliore rosso della meta: il progresso si vede senza interfaccia. Si appoggia su
`Building.SetTorch`.

### 3. Salire in cima per vedere
In cima a una torre o su una vetta la minimappa si riempie per un raggio ampio. Arrampicarsi ha
uno scopo; dall'alto si sceglie dove andare.

### 4. Il diario dei luoghi
Entrando in un luogo nuovo il gioco ne fissa un'immagine (come uno schizzo) in un diario da
sfogliare al tavolo (già in `DESIGN.md`: "si leggono i frammenti"). Memoria del viaggio, e il posto
naturale per i frammenti di storia.

### 5. Orientarsi col cielo
Nessuna bussola: il pianeta a falce o un braccio della galassia sorgono sempre dalla stessa parte.
Chi impara il cielo sa dove andare anche di notte. Zero interfaccia.

### 6. Caccia e pesca
L'arco caccia maiali e conigli, i pesci si colpiscono nell'acqua bassa; la carne si cuoce al camino
e vale più delle mele (già in `DESIGN.md`). In più: gli animali diventano diffidenti dove si caccia
spesso, così si è spinti a spostarsi.

### 7. Un compagno animale
Una volpe o un cane trovato in un borgo che segue il giocatore, fiuta scheletri e creature
notturne prima di lui (si ferma, ringhia). Non combatte, non porta oggetti. Contrasto forte con il
nome "Alone": forse lo rafforza, forse lo tradisce. Da pesare.

### 8. Il tempo che morde
I fulmini colpiscono gli alberi alti e li incendiano; la pioggia spegne le fiaccole accese (un
rifugio va tenuto vivo); nebbia nelle valli all'alba, dove la lanterna non aiuta e ci si perde.

### 9. Torri occupate
Alcune torri sono abitate dagli scheletri; liberarle apre un baule con qualcosa di raro (frecce
migliori, un pezzo di corazza, un frammento di storia). Un motivo per combattere dove serve, senza
riempire le notti.

## Sconsigliate

- **Attrezzi che si consumano**: macchinoso.
- **Fame che scende col tempo**: trasforma l'esplorazione in una corsa al cibo.
- **Stagioni**: costose sui materiali del terreno (e sul loro gemello GLSL) per poco frutto.

## Domande aperte

1. Cosa interessa di più: la tensione notturna (1, 2, 8), l'esplorazione premiata (3, 4, 5, 9) o
   la vita quotidiana nel mondo (6, 7)?
2. Un compagno animale va contro lo spirito di "Alone" o lo rafforza per contrasto?
3. Le torri restano luoghi tranquilli da esplorare, o alcune possono essere una sfida?
