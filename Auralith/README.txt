AURALITH 10.0 - ONE EDITION
Windows 11 x64 | sorgente incluso | gratuito

INSTALLAZIONE
1. Chiudere Auralith 8/9 anche dalla barra di sistema.
2. Eseguire AuralithSetup.exe. Il sorgente e incorporato nell'installer.
3. Serve .NET 8 SDK gia installato e accesso ai pacchetti NuGet. Non serve PowerShell.
4. Installazione per utente in %LOCALAPPDATA%\Auralith\App.
5. Se l'installer o dotnet sono bloccati dalle policy aziendali, chiedere autorizzazione IT; non disabilitare le policy.
   L'eseguibile non e firmato Authenticode. Il pacchetto non include una build .NET precompilata.
6. Log in %LOCALAPPDATA%\Auralith\update.log. Se una compilazione fallisce la build precedente non viene sostituita.

AGGIORNAMENTI
Menu Aggiornamenti > Importa pacchetto ZIP / Ripristina versione precedente.
Il programma lancia AuralithSetup.exe dalla directory stabile %LOCALAPPDATA%\Auralith.
Il nuovo progetto viene compilato in staging prima dello scambio App/Previous.
La cartella dati storica %LOCALAPPDATA%\WolfMusic3 non viene cancellata o riscritta dall'installer.
Il rollback riguarda i file applicativi, non i dati personali. Se si torna alla 9.0, l'updater di quella build e ancora PowerShell; per ripristinare di nuovo usare AuralithSetup.exe -mode Rollback.
Canale remoto opzionale: manifest HTTPS con version, url, sha256. Nessun server configurato. Usare soltanto una fonte fidata; SHA256 non sostituisce una firma digitale.

MUSIC HUB
I player ufficiali Spotify, YouTube, YouTube Music e Apple Music ora sono nella stessa finestra dell'app tramite WebView2 separati e profili persistenti. Cercare titolo/artista/album, selezionare il servizio, usare Apri qui. Dentro la vista si puo cercare ancora, navigare e tornare al player Auralith mantenendo la sessione. Riprendi ultima sessione evita di ricaricare il sito. Chiudi servizio termina il WebView.
Non e un client streaming indipendente: il catalogo resta quello ufficiale. Spotify Premium non garantisce il supporto DRM di WebView2; login, riproduzione, navigazione e sessioni multimediali di Windows dipendono dal servizio. Nessun aggiramento DRM, nessuna acquisizione password. I servizi possono interrompere la riproduzione in background.

CINEMA / DOMINIO
Win+L resta la schermata sicura Windows. Ctrl+Alt+C apre Cinema prima del blocco. Nessun criterio di dominio viene modificato.

VERIFICHE
Installer Go compilato per Windows x64 in ambiente Linux. Sintassi JavaScript verificata. Compilazione/esecuzione WPF, DRM, aggiornamenti e rollback effettivi non collaudati su Windows.
