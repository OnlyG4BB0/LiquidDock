<p align="center"><img src="docs/barra.png" alt="LiquidDock" width="760"></p>

<h1 align="center">LiquidDock</h1>

<p align="center">Una barra in stile Apple, in vetro liquido, al posto della barra delle applicazioni di Windows 11.<br>
Scritta da zero in C#, senza dipendenze. Usa circa 23 MB di RAM.</p>

## Cosa fa

- **Vetro vero**: rifrazione, riflessi e sfondo che cambia dal vivo
- **App fissate e aperte**, con ingrandimento al passaggio del mouse; si riordinano trascinando
- **Esegui come amministratore** dal clic destro, sia nella barra sia nel pannello delle app
- **Numeri e avanzamenti** sulle icone: messaggi non letti, download in corso
- **Tasto Windows**: apre un pannello con ricerca, tutte le app e cartelle
- **App in background**, con le icone ridisegnate nitide
- **Centro notifiche** con notifiche, calendario, volume, luminosità e musica
- **Wi-Fi, Bluetooth, audio e batteria**: doppio clic o pressione lunga sull'icona per aprire la pagina
- **Riquadro del volume** in vetro
- **Icone del desktop**: ne ricorda le posizioni e le rimette a posto se Windows le sposta al riavvio
- **A scomparsa** quando una finestra la copre, oppure sempre visibile

<p align="center">
  <img src="docs/impostazioni.png" alt="Impostazioni" height="430">
  &nbsp;
  <img src="docs/centro.png" alt="Centro notifiche" height="430">
</p>

## Installare

Serve **Windows 11**. Non servono permessi di amministratore.

1. Scarica lo zip dall'ultima [release](../../releases/latest) ed estrailo.
2. Apri `Installa.cmd`.

La barra si accende subito e parte da sola a ogni accesso. Il programma non è firmato, quindi Windows SmartScreen può mostrare un avviso.

**Dai sorgenti**: scarica la repo e apri `Installa.cmd`. Se manca l'eseguibile lo compila da solo, con il compilatore C# già incluso in Windows. Per compilare soltanto: `Compila.ps1`.

## Usare

<p align="center"><img src="docs/amministratore.png" alt="Esegui come amministratore dal menu del clic destro" width="440"></p>

| Per fare questo | Così |
|---|---|
| Aprire come amministratore | clic destro → *Esegui come amministratore*, oppure `Ctrl`+`Maiusc`+clic; nel pannello `Ctrl`+`Maiusc`+`Invio` |
| Aprire un'altra finestra della stessa app | `Maiusc`+clic, oppure clic con la rotella |
| Passare a un'app fissata | `Windows`+`1`…`9`, nell'ordine della barra |
| Vedere reti, dispositivi, audio e batteria | doppio clic o pressione lunga sull'icona |
| Mostrare il desktop | clic destro su una zona vuota → *Mostra desktop* |

- **Impostazioni**: clic destro su una zona vuota della barra, oppure cerca "LiquidDock" con il tasto Windows
- **Tornare alla barra di Windows**: pulsante nelle impostazioni
- **Disinstallare**: *Impostazioni di Windows → App → App installate → LiquidDock*, oppure `Disinstalla.cmd`

Se il programma si chiude per un errore, la barra di Windows torna da sola.

## Com'è fatto

Solo API di Windows, chiamate direttamente da C# 5 su .NET Framework 4.8. Pannelli, notifiche, lettura delle icone e controllo del desktop sono processi separati che si chiudono appena finito: così nella barra non resta memoria occupata.

| File | Contenuto |
|---|---|
| `Program.cs` | avvio, installazione, disinstallazione |
| `App.cs`, `Native.cs` | finestre, configurazione, dichiarazioni di Windows |
| `Glass.cs`, `Anim.cs` | vetro, testo, animazioni |
| `Dock.cs`, `Tray.cs` | barra e icone delle app in background |
| `Distintivi.cs` | numeri e avanzamenti sulle icone |
| `Launcher.cs`, `Folders.cs` | pannello delle app e cartelle |
| `Centro.cs`, `Pagine.cs`, `Reti.cs`, `Audio.cs`, `Osd.cs` | centro notifiche, pagine Wi-Fi, Bluetooth, audio e batteria, volume |
| `Scrivania.cs` | posizioni delle icone del desktop |
| `Impostazioni.cs` | finestra delle impostazioni |
| `Icons.cs`, `Cache.cs`, `Shell.cs` | icone, app installate, avvio dei programmi |

## Limiti noti

- I numeri compaiono per le app che li mandano alla barra delle applicazioni, come Telegram, Discord e i download di Chrome. Le app dello Store, come WhatsApp, usano un'altra strada e di solito non li mostrano.
- Per un'app già aperta quando la barra si avvia, i numeri possono arrivare solo dopo averla riaperta.

Provato finora su un solo PC con un solo schermo (1920×1080, scala 125%). Non ancora provati dal vivo: più monitor, collegamento a una nuova rete Wi-Fi, collegamento di cuffie Bluetooth, cambio dell'uscita audio.
