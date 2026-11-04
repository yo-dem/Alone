# Varie

Cronaca delle richieste e dei giudizi dell'utente. In ordine di scrittura, non sempre di data; `[gg/10]` è il giorno di ottobre 2026. Una voce può superare quelle prima: conta l'ultima.

- **Approvati e da non toccare**: le campanelle luminose e i lupini.
- Il barattolo dei semi è cubico; in mano è grande e tagliato in basso (non si vede che manca la mano).
- Menu: mettere in pausa mondo, orologio e animazioni; in finestra liberare il puntatore per usare
  altre applicazioni. Dopo aver perso il focus, un clic sulla finestra riattiva i tasti del menu.
- [7/10] Giorno e notte durano 15 minuti reali ciascuno (scelta dell'utente del 7 ottobre 2026; prima il
  ciclo intero era di 20 minuti).
- [2/10] Questo repository (`yo-dem/Alone`, privato) parte dallo stato del 2 ottobre 2026, rinominato.
- I salvataggi vecchi non contano più: il formato si può cambiare senza preoccuparsi di loro.
- [31/10] **"Questa è la seconda volta che mentre ho il gioco aperto si chiude silenziosamente"**. Nel registro di Windows 4 crash dal 29/10, tutti nel driver NVIDIA, stesso punto, stesso indirizzo di shader, da 1 a 3 minuti dall'avvio. Fatto: blindato l'unico indice calcolato da dati negli shader (colori della zuppa nell'acqua). Causa non dimostrata: il crash non si riproduce a comando. Consigliato aggiornare il driver, fermo a febbraio 2023. Da giudicare col tempo.
- [01/11] **"Si è appena verificato il crash, verifica se è dovuto al driver"**. Quinto crash, 11:09:53, 2 minuti dopo l'avvio, in Release compilato alle 11:07 e quindi con la protezione del 31/10 sull'indice dei colori: **quella protezione non lo ha risolto**. Identico ai precedenti: `nvoglv64.dll` 31.0.15.3118 (febbraio 2023), offset 0x191f4d5, c0000409, "SM Warp Exception: Out Of Range Register", stesso indirizzo di shader 0x6c12b72. In 30 giorni tutti gli errori `nvlddmkm` vengono da Alone e cominciano il 29/10, col driver invariato: lo fa cadere il driver, ma lo innesca qualcosa del gioco arrivato attorno a quella data. Non si riproduce a comando. Passo deciso: aggiornare il driver e vedere se torna.
- [04/11] **"Il crash dopo l'aggiornamento dei driver non si è più ripresentato"**. Chiuso: la causa era il driver NVIDIA di febbraio 2023.
- [04/11] **Brainstorming sulla direzione del gioco**, partito da "non vedo ancora un vero scopo del gioco" e "servono meccaniche che rendano già usabili le cose che ci sono nel mondo". Deciso dall'utente: continente finito di circa 30 km, poi oceano con isolotti-miniera (cristalli, vetro, ferro); partenza casuale con un villaggio acceso vicino; meta visibile come bagliore rosso di notte: un villaggio con mura alte in fiamme, pieno di nemici, da sterminare con una forza altissima (esperienza e corazze dalle fornaci) per attivare l'ultima macchina, un'IA che rivela di essere il mondo; mezzi: barca, poi grande nave da pilotare, poi locomotiva (mongolfiera tolta); riparare dando i materiali (legna al ponte); scheletri presso le strade, di notte zombie e altre creature che cacciano a meno di essere in casa. Il problema posto: in un mondo aperto un ostacolo in un punto si manca. Tutto in `docs/DESIGN.md`, riscritto. Ordine dei lavori proposto, da confermare.
