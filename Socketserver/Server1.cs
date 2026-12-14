// ============================================================================
// Einfacher TCP-Echo-Server (ohne Verschlüsselung)
//
// Ablauf:
//  1. Server öffnet Port 5000 und wartet auf Clients.
//  2. Jeder Client bekommt einen eigenen Thread.
//  3. Der Server schickt "Willkommen!" und antwortet auf jede Nachricht
//     mit "Empfangen: <Nachricht>".
//
// Achtung: Die Daten werden im Klartext übertragen. Jeder im Netzwerk
// könnte mitlesen. Genau dafür gibt es in der anderen Version TLS.
// ============================================================================

using System;                // Console, Exception, ...
using System.Net;            // IPAddress
using System.Net.Sockets;    // TcpListener, TcpClient, NetworkStream
using System.Text;           // Encoding (Text <-> Bytes)
using System.Threading;      // Thread

class Program
{
    // Einstiegspunkt des Programms
    static void Main()
    {
        // TcpListener = "Lauscher" auf einem Port.
        // IPAddress.Any = auf allen Netzwerkkarten des PCs lauschen
        // 5000 = Portnummer, über die Clients den Server erreichen
        TcpListener server = new TcpListener(IPAddress.Any, 5000);

        // Port öffnen: Ab jetzt können sich Clients verbinden
        server.Start();
        Console.WriteLine("Server gestartet auf Port 5000...");

        // Endlosschleife: Der Server soll dauerhaft neue Clients annehmen
        while (true)
        {
            // Wartet (blockiert), bis sich ein Client verbindet.
            // Ergebnis: ein TcpClient-Objekt für genau diesen Client.
            TcpClient client = server.AcceptTcpClient();

            // Für jeden Client einen eigenen Thread anlegen, der die Methode
            // HandleClient ausführt. So blockiert ein Client nicht die anderen.
            Thread clientThread = new Thread(HandleClient);

            // Thread starten und den Client als Parameter übergeben
            clientThread.Start(client);
        }
    }

    // Wird für jeden Client in einem eigenen Thread ausgeführt.
    // Der Parameter ist vom Typ "object", weil Thread.Start(...) das so verlangt.
    static void HandleClient(object obj)
    {
        // object zurück in TcpClient umwandeln (Typumwandlung / Cast)
        TcpClient client = (TcpClient)obj;

        // NetworkStream = der Datenstrom zum Client.
        // Darüber wird gelesen (Read) und geschrieben (Write).
        NetworkStream stream = client.GetStream();

        // Begrüßung: Text in Bytes umwandeln (ASCII = einfache Zeichen,
        // keine Umlaute!) \r\n = Zeilenumbruch
        byte[] buffer = Encoding.ASCII.GetBytes("Willkommen!\r\n");

        // Begrüßung an den Client senden
        stream.Write(buffer, 0, buffer.Length);

        // Endlosschleife: Nachrichten des Clients bearbeiten
        while (true)
        {
            try
            {
                // Neuen leeren Puffer (1024 Bytes) für die eingehende Nachricht
                buffer = new byte[1024];

                // Read wartet, bis der Client etwas sendet.
                // Rückgabe = Anzahl der tatsächlich gelesenen Bytes.
                int bytesRead = stream.Read(buffer, 0, buffer.Length);

                // 0 Bytes = Client hat die Verbindung beendet -> Schleife verlassen
                if (bytesRead == 0) break;

                // Bytes in Text umwandeln (nur die tatsächlich gelesenen Bytes)
                string receivedText = Encoding.ASCII.GetString(buffer, 0, bytesRead);

                // Auf der Server-Konsole ausgeben.
                // Trim() entfernt Leerzeichen und Zeilenumbrüche am Anfang/Ende.
                Console.WriteLine("Client: " + receivedText.Trim());

                // Antwort bauen und in Bytes umwandeln
                byte[] response = Encoding.ASCII.GetBytes("Empfangen: " + receivedText);

                // Antwort zurück an den Client schicken (Echo)
                stream.Write(response, 0, response.Length);
            }
            catch
            {
                // Bei jedem Fehler (z.B. Client abgestürzt) die Schleife beenden
                break;
            }
        }

        // Verbindung zum Client schließen und Ressourcen freigeben
        client.Close();
    }
}