using System.IO;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Ablage der Programmdaten (Ereignisprotokoll). Die Daten liegen – wie bei den anderen
/// Projekten – getrennt vom Programm im Datenordner unter MWG_DATASPACE.
/// </summary>
public static class Storage
{
    /// <summary>Name des Projektordners im Datenbereich.</summary>
    private const string ProjectName = "CS_003.03_SystemMonitor";

    /// <summary>Schützt die Protokolldatei vor gleichzeitigem Schreiben aus mehreren Threads.</summary>
    private static readonly object LogLock = new();

    /// <summary>
    /// Datenordner: %MWG_DATASPACE%\CS_003.03_SystemMonitor.
    /// Ist die Umgebungsvariable nicht gesetzt, wird D:\Dataspace verwendet.
    /// </summary>
    public static string DataDir
    {
        get
        {
            var root = Environment.GetEnvironmentVariable("MWG_DATASPACE");
            if (string.IsNullOrWhiteSpace(root))
            {
                root = @"D:\Dataspace";
            }
            return Path.Combine(root, ProjectName);
        }
    }

    /// <summary>Pfad der Protokolldatei mit allen WLAN-, Netzwerk- und USB-Ereignissen.</summary>
    public static string LogFile => Path.Combine(DataDir, "ereignisse.log");

    /// <summary>Datei, in der die gewählte Dauer von Cooler Boost (Minuten) gemerkt wird.</summary>
    private static string BoostMinutesFile => Path.Combine(DataDir, "cooler-boost-minuten.txt");

    /// <summary>Liest die zuletzt gewählte Cooler-Boost-Dauer in Minuten; null, wenn nichts gespeichert oder unlesbar.</summary>
    public static int? LoadBoostMinutes()
    {
        try
        {
            return int.TryParse(File.ReadAllText(BoostMinutesFile).Trim(), out var minutes) ? minutes : null;
        }
        catch (Exception)
        {
            return null;   // Datei fehlt oder Laufwerk nicht da: Voreinstellung verwenden.
        }
    }

    /// <summary>Merkt die gewählte Cooler-Boost-Dauer. Schreibfehler werden bewusst ignoriert (nur eine Komfortfunktion).</summary>
    /// <param name="minutes">Dauer in Minuten (0 = unbegrenzt).</param>
    public static void SaveBoostMinutes(int minutes)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(BoostMinutesFile, minutes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception)
        {
            // Absichtlich ignoriert.
        }
    }

    /// <summary>
    /// Liest die vom Benutzer freigegebenen Controller-Firmware-Versionen aus <c>luefter-freigabe.txt</c> (eine je Zeile,
    /// Zeilen mit „#“ sind Kommentare). Leer, wenn die Datei fehlt.
    /// </summary>
    public static IReadOnlyList<string> LoadApprovedFirmware()
    {
        try
        {
            return File.ReadAllLines(Path.Combine(DataDir, "luefter-freigabe.txt"))
                .Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToArray();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>Datei mit der Sicherung der Lüfterkennlinie; existiert nur, solange eine feste Drehzahl eingestellt ist.</summary>
    public static string FanBackupFile => Path.Combine(DataDir, "luefter-sicherung.txt");

    /// <summary>Datei, in der die höchsten gesehenen Lüfterdrehzahlen (Prozessor, Grafik) gemerkt werden.</summary>
    private static string FanMaxFile => Path.Combine(DataDir, "luefter-maximum.txt");

    /// <summary>Liest die gemerkten Höchstdrehzahlen („cpu gpu“); null, wenn nichts gespeichert ist.</summary>
    public static (int Cpu, int Gpu)? LoadFanMax()
    {
        try
        {
            var parts = File.ReadAllText(FanMaxFile).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 2 && int.TryParse(parts[0], out var cpu) && int.TryParse(parts[1], out var gpu) ? (cpu, gpu) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Merkt die höchsten gesehenen Lüfterdrehzahlen. Schreibfehler werden bewusst ignoriert.</summary>
    public static void SaveFanMax(int cpu, int gpu)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(FanMaxFile, $"{cpu} {gpu}");
        }
        catch (Exception)
        {
            // Absichtlich ignoriert: nur eine Komfortfunktion.
        }
    }

    /// <summary>
    /// Hängt eine Zeile an das Protokoll an. Fehler beim Schreiben (z. B. Datenlaufwerk fehlt)
    /// werden bewusst verschluckt: Ein Protokollproblem darf die Überwachung nicht stoppen.
    /// </summary>
    public static void AppendLog(string line)
    {
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(DataDir);
                File.AppendAllText(LogFile, line + Environment.NewLine);
            }
        }
        catch (Exception)
        {
            // Absichtlich ignoriert, siehe Zusammenfassung oben.
        }
    }
}
