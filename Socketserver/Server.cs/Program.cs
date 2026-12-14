// ============================================================================
// TLS-verschlüsselter Chat (Server + Client in EINEM Programm)
//
// Idee:
//  - Beim Start wählt man "s" (Server) oder "c" (Client).
//  - Der Server wartet auf Port 5000 auf Clients und leitet jede Nachricht
//    an alle anderen Clients weiter (Gruppenchat).
//  - Die Verbindung läuft über TCP und ist mit TLS verschlüsselt (wie HTTPS).
// ============================================================================

// --- using = Namensräume (Bibliotheken) einbinden ---
using System;                                   // Grundfunktionen (Console, Exception, ...)
using System.Net;                               // IPAddress
using System.Net.Sockets;                       // TcpListener, TcpClient (TCP-Verbindungen)
using System.Text;                              // Encoding (Text <-> Bytes umwandeln)
using System.Threading;                         // Thread (mehrere Abläufe gleichzeitig)
using System.Collections.Generic;               // List<>, Dictionary<>
using System.Net.Security;                      // SslStream (verschlüsselter Datenstrom)
using System.Security.Cryptography.X509Certificates; // X509Certificate2 (Zertifikate)
using System.Security.Authentication;           // SslProtocols (TLS-Version wählen)

class Program
{
    // Liste aller aktuell verbundenen Clients (nur die TCP-Verbindungen).
    static List<TcpClient> clients = new List<TcpClient>();

    // Zu jedem Client merken wir uns seinen verschlüsselten Stream (SslStream).
    // Über diesen Stream wird gesendet und empfangen.
    // Dictionary = Schlüssel (TcpClient) -> Wert (SslStream)
    static Dictionary<TcpClient, SslStream> clientStreams =
        new Dictionary<TcpClient, SslStream>();

    // Sperr-Objekt für "lock". Mehrere Threads greifen auf die Liste und das
    // Dictionary oben zu. Mit lock darf immer nur EIN Thread gleichzeitig
    // hinein, sonst könnten sich die Threads gegenseitig die Daten kaputt machen.
    static object lockObject = new object();

    // Name, der vor den Nachrichten des Servers steht (Standard: "Server").
    static string serverUsername = "Server";

    // ------------------------------------------------------------------------
    // Lädt das Server-Zertifikat (enthält den PRIVATEN Schlüssel).
    // Nur der Server braucht diese Datei. Sie ist mit einem Passwort geschützt.
    // ------------------------------------------------------------------------
    static X509Certificate2 LoadCertificate()
    {
        // Datei im aktuellen Arbeitsverzeichnis (.p12 = Zertifikat + privater Schlüssel)
        string certificatePath = "zertifikat.p12";

        // Passwort abfragen, mit dem die .p12-Datei geschützt ist
        Console.Write("Zertifikat-Passwort: ");
        string password = Console.ReadLine();

        // Zertifikat aus der Datei laden und zurückgeben.
        // Exportable = der Schlüssel darf aus dem Speicher wieder exportiert werden
        return new X509Certificate2(
            certificatePath,
            password,
            X509KeyStorageFlags.Exportable
        );
    }

    // ------------------------------------------------------------------------
    // Einstiegspunkt: Hier startet das Programm.
    // ------------------------------------------------------------------------
    static void Main(string[] args)
    {
        Console.Write("Möchtest du Server oder Client starten? (s/c): ");

        // Eingabe lesen und in Kleinbuchstaben umwandeln ("S" wird zu "s")
        string choice = Console.ReadLine().ToLower();

        if (choice == "s")
        {
            // --- SERVER-Modus ---
            Console.Write("Benutzername für Server: ");
            serverUsername = Console.ReadLine();

            // Wurde nichts (oder nur Leerzeichen) eingegeben -> Standardname
            if (string.IsNullOrWhiteSpace(serverUsername))
                serverUsername = "Server";

            StartServer();
        }
        else if (choice == "c")
        {
            // --- CLIENT-Modus ---
            StartClient();
        }
        else
        {
            // weder s noch c
            Console.WriteLine("Ungültige Eingabe.");
        }
    }

    // ========================================================================
    // SERVER
    // ========================================================================
    static void StartServer()
    {
        TcpListener server = null;           // wartet auf eingehende Verbindungen
        X509Certificate2 certificate = null; // das Server-Zertifikat

        try
        {
            // Zertifikat laden (fragt das Passwort ab)
            certificate = LoadCertificate();

            Console.WriteLine("[Server] Zertifikat erfolgreich geladen.");

            int port = 5000;

            // IPAddress.Any = auf ALLEN Netzwerkkarten/IP-Adressen des PCs lauschen
            server = new TcpListener(IPAddress.Any, port);

            // Ab jetzt ist der Port offen und Clients können sich verbinden
            server.Start();

            Console.WriteLine($"[{serverUsername}] Gestartet auf Port {port}");

            // Eigener Thread, damit der Server nebenbei selbst Nachrichten
            // eintippen kann, während er gleichzeitig auf Clients wartet.
            Thread sendThread = new Thread(ServerSendMessages);
            sendThread.Start();

            // Endlosschleife: immer wieder auf neue Clients warten
            while (true)
            {
                // Blockiert (wartet), bis sich ein Client verbindet.
                // Dann erhalten wir ein TcpClient-Objekt für genau diesen Client.
                TcpClient client = server.AcceptTcpClient();

                // Client in die Liste eintragen (mit lock, da mehrere Threads zugreifen)
                lock (lockObject)
                {
                    clients.Add(client);
                }

                Console.WriteLine("[Server] Neuer Client verbunden.");

                // Für JEDEN Client einen eigenen Thread starten.
                // So kann der Server mehrere Clients gleichzeitig bedienen.
                // "() => ..." ist eine Lambda-Funktion, die HandleClient aufruft.
                Thread clientThread = new Thread(
                    () => HandleClient(client, certificate)
                );

                clientThread.Start();
            }
        }
        catch (Exception e)
        {
            // Fehler (z.B. falsches Passwort, Port belegt) anzeigen
            Console.WriteLine("[Server Fehler]: " + e.Message);
        }
        finally
        {
            // finally läuft IMMER: aufräumen
            // "?." = nur aufrufen, wenn das Objekt nicht null ist
            server?.Stop();
            certificate?.Dispose();
        }
    }

    // ------------------------------------------------------------------------
    // Läuft in einem eigenen Thread pro Client.
    // Baut die TLS-Verbindung auf und liest dann dauernd dessen Nachrichten.
    // ------------------------------------------------------------------------
    static void HandleClient(TcpClient client, X509Certificate2 certificate)
    {
        SslStream stream = null;

        try
        {
            // Den normalen TCP-Stream in einen SslStream "einpacken".
            // false = Der darunterliegende Stream wird beim Schließen mitgeschlossen.
            stream = new SslStream(client.GetStream(), false);

            // TLS-Handshake aus Sicht des Servers:
            // Der Server schickt sein Zertifikat an den Client und
            // einigt sich mit ihm auf einen Schlüssel für die Verschlüsselung.
            stream.AuthenticateAsServer(
                certificate,                          // unser Zertifikat
                clientCertificateRequired: false,     // Client muss KEIN eigenes Zertifikat haben
                enabledSslProtocols: SslProtocols.Tls12, // nur TLS 1.2 erlauben
                checkCertificateRevocation: false     // keine Sperrliste prüfen (selbst signiert)
            );

            // Jetzt ist die Verbindung verschlüsselt -> Stream speichern,
            // damit wir später Nachrichten an diesen Client schicken können.
            lock (lockObject)
            {
                clientStreams[client] = stream;
            }

            Console.WriteLine("[Server] TLS-Verbindung erfolgreich hergestellt.");

            // Puffer: In dieses Byte-Array werden empfangene Daten geschrieben.
            // Maximal 1024 Bytes pro Lesevorgang.
            byte[] buffer = new byte[1024];

            // Endlosschleife: Nachrichten dieses Clients empfangen
            while (true)
            {
                // Read blockiert, bis Daten ankommen. Rückgabe = Anzahl gelesener Bytes.
                int bytesRead = stream.Read(buffer, 0, buffer.Length);

                // 0 Bytes bedeutet: Der Client hat die Verbindung geschlossen
                if (bytesRead == 0)
                    break;

                // Bytes wieder in Text (UTF-8) umwandeln
                string msg = Encoding.UTF8.GetString(buffer, 0, bytesRead);

                // Nachricht auf der Server-Konsole anzeigen
                Console.WriteLine(msg);

                // Nachricht an alle ANDEREN Clients weiterleiten
                // (der Absender "client" selbst bekommt sie nicht zurück)
                BroadcastMessage(msg, client);
            }
        }
        catch (Exception e)
        {
            // Passiert z.B., wenn der Client abrupt beendet wird
            Console.WriteLine("[Server] Verbindung beendet: " + e.Message);
        }
        finally
        {
            // Aufräumen: Client aus den Listen entfernen
            lock (lockObject)
            {
                clients.Remove(client);
                clientStreams.Remove(client);
            }

            // Verbindung sauber schließen
            stream?.Dispose();
            client.Close();

            Console.WriteLine("[Server] Client getrennt.");
        }
    }

    // ------------------------------------------------------------------------
    // Läuft in eigenem Thread: Der Server kann selbst Nachrichten
    // in die Konsole tippen, die an alle Clients gehen.
    // ------------------------------------------------------------------------
    static void ServerSendMessages()
    {
        while (true)
        {
            // Eingabeaufforderung mit dem Servernamen
            Console.Write($"[{serverUsername}]: ");

            // Wartet, bis der Benutzer eine Zeile eingibt und Enter drückt
            string message = Console.ReadLine();

            // Leere Eingaben ignorieren
            if (!string.IsNullOrEmpty(message))
            {
                // Name vor die Nachricht setzen, z.B. "[Server]: Hallo"
                string fullMessage = $"[{serverUsername}]: {message}";

                // sender = null: Es gibt keinen Absender-Client, also
                // bekommen ALLE Clients die Nachricht.
                BroadcastMessage(fullMessage, null);
            }
        }
    }

    // ------------------------------------------------------------------------
    // Schickt eine Nachricht an alle Clients außer dem Absender.
    // ------------------------------------------------------------------------
    static void BroadcastMessage(string message, TcpClient sender)
    {
        // Text in Bytes umwandeln (im Netzwerk können nur Bytes übertragen werden)
        byte[] data = Encoding.UTF8.GetBytes(message);

        // lock: Während wir die Clients durchgehen, darf kein anderer Thread
        // das Dictionary ändern (sonst Absturz).
        lock (lockObject)
        {
            // Alle Einträge (Client + Stream) durchgehen
            foreach (var entry in clientStreams)
            {
                // Den Absender überspringen
                if (entry.Key != sender)
                {
                    try
                    {
                        // Bytes über den verschlüsselten Stream senden
                        entry.Value.Write(data, 0, data.Length);
                    }
                    catch (Exception e)
                    {
                        // Ein Client ist evtl. gerade weg -> Fehler nur anzeigen,
                        // die anderen Clients sollen die Nachricht trotzdem bekommen.
                        Console.WriteLine("[Broadcast Fehler]: " + e.Message);
                    }
                }
            }
        }
    }

    // ========================================================================
    // CLIENT
    // ========================================================================
    static void StartClient()
    {
        try
        {
            // Wohin soll verbunden werden?
            Console.Write("IP-Adresse des Servers: ");
            string serverIp = Console.ReadLine();

            // Port muss derselbe sein wie beim Server
            int port = 5000;

            Console.Write("Benutzername: ");
            string username = Console.ReadLine();

            // Standardname, falls nichts eingegeben wurde
            if (string.IsNullOrWhiteSpace(username))
                username = "Client";

            // Öffentliches Zertifikat laden (enthält KEINEN privaten Schlüssel).
            // Damit prüft der Client später, ob er wirklich mit dem richtigen
            // Server spricht.
            X509Certificate2 trustedCertificate =
                new X509Certificate2("zertifikat.crt");

            // Fingerabdruck (Thumbprint) des Zertifikats.
            // Hinweis: Diese Variable wird weiter unten nicht verwendet,
            // dort wird stattdessen GetCertHashString() verglichen.
            string trustedFingerprint = trustedCertificate.Thumbprint;

            // TCP-Verbindung zum Server aufbauen (noch unverschlüsselt)
            TcpClient client = new TcpClient(serverIp, port);

            Console.WriteLine("[Client] TCP-Verbindung hergestellt.");

            // TLS-Stream erzeugen. Der dritte Parameter ist eine eigene
            // Prüf-Funktion (Callback), die entscheidet, ob wir dem
            // Zertifikat des Servers vertrauen.
            SslStream stream = new SslStream(
                client.GetStream(),
                false,
                (sender, certificate, chain, errors) =>
                {
                    // Kein Zertifikat erhalten -> Verbindung ablehnen
                    if (certificate == null)
                        return false;

                    // "Certificate Pinning": Wir vertrauen NUR dem Zertifikat,
                    // dessen Hash mit unserer lokalen .crt-Datei übereinstimmt.
                    // Das ist nötig, weil das Zertifikat selbst signiert ist und
                    // keine offizielle Stelle (CA) es bestätigt hat.
                    // true = vertrauen, false = Verbindung abbrechen
                    return certificate.GetCertHashString() ==
                           trustedCertificate.GetCertHashString();
                }
            );

            // TLS-Handshake aus Sicht des Clients.
            // serverIp ist der Servername, auf den sich die Prüfung bezieht.
            stream.AuthenticateAsClient(serverIp);

            Console.WriteLine("[Client] TLS-Verbindung erfolgreich hergestellt.");

            // ---- Thread 1: Nachrichten EMPFANGEN ----
            // Läuft parallel zum Senden, damit man gleichzeitig tippen
            // und Nachrichten anderer lesen kann.
            Thread receiveThread = new Thread(() =>
            {
                byte[] buffer = new byte[1024];

                try
                {
                    while (true)
                    {
                        // Wartet auf Daten vom Server
                        int bytesRead = stream.Read(buffer, 0, buffer.Length);

                        // 0 Bytes = Server hat die Verbindung geschlossen
                        if (bytesRead == 0)
                            break;

                        // Bytes -> Text
                        string msg = Encoding.UTF8.GetString(buffer, 0, bytesRead);

                        // Nachricht anzeigen und danach die Eingabeaufforderung
                        // "> " neu ausgeben, damit die Konsole ordentlich aussieht
                        Console.WriteLine("\n" + msg);
                        Console.Write("> ");
                    }
                }
                catch
                {
                    // Fehler beim Lesen = Verbindung ist weg
                    Console.WriteLine("[Client] Verbindung getrennt.");
                }
            });

            // ---- Thread 2: Nachrichten SENDEN ----
            Thread sendThread = new Thread(() =>
            {
                try
                {
                    while (true)
                    {
                        Console.Write("> ");

                        // Wartet auf Eingabe des Benutzers
                        string message = Console.ReadLine();

                        // Leere Zeilen nicht senden, sondern neu anfangen
                        if (string.IsNullOrEmpty(message))
                            continue;

                        // Benutzername davorsetzen, z.B. "[Max]: Hallo"
                        string fullMessage = $"[{username}]: {message}";

                        // Text -> Bytes
                        byte[] data = Encoding.UTF8.GetBytes(fullMessage);

                        // Verschlüsselt an den Server senden
                        stream.Write(data, 0, data.Length);
                    }
                }
                catch
                {
                    Console.WriteLine("[Client] Fehler beim Senden.");
                }
            });

            // Beide Threads starten (laufen jetzt gleichzeitig)
            receiveThread.Start();
            sendThread.Start();

            // Join = Hauptprogramm wartet, bis die Threads fertig sind.
            // Ohne Join würde das Programm sofort weiterlaufen und aufräumen.
            receiveThread.Join();
            sendThread.Join();

            // Aufräumen: Stream, Zertifikat und Verbindung schließen
            stream.Dispose();
            trustedCertificate.Dispose();
            client.Close();
        }
        catch (Exception e)
        {
            // z.B. Server nicht erreichbar, Zertifikat stimmt nicht,
            // zertifikat.crt nicht gefunden, ...
            Console.WriteLine("[Client Fehler]: " + e.Message);
        }
    }
}