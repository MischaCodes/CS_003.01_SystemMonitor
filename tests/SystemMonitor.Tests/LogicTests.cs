using SystemMonitor.Domain;
using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

// Tests für die reine Logik der Schicht „Services“: Ausfallerkennung und Netzwerkdiagnose nach OSI-Schichten.
// Sie brauchen weder Hardware noch Netzwerk und laufen deshalb überall gleich.

/// <summary>Tests für <see cref="OutageTracker"/>: Wann gilt eine Folge von Messungen als Ausfall?</summary>
public class OutageTrackerTests
{
    private static readonly DateTime T0 = new(2026, 12, 20, 12, 0, 0);

    // Ein einzelner verlorener Ping ist normal und darf keinen Ausfall melden.
    [Fact]
    public void EinzelnerFehler_IstKeinAusfall()
    {
        var tracker = new OutageTracker(3);
        Assert.Equal(OutageTracker.Change.None, tracker.Report(false, T0, out _));
        Assert.Equal(OutageTracker.Change.None, tracker.Report(true, T0.AddSeconds(2), out _));
        Assert.False(tracker.InOutage);
    }

    // Erst der dritte Fehlversuch in Folge beginnt einen Ausfall – und nur einmal.
    [Fact]
    public void DrittFehlerInFolge_BeginntAusfall_NurEinmal()
    {
        var tracker = new OutageTracker(3);
        tracker.Report(false, T0, out _);
        tracker.Report(false, T0.AddSeconds(2), out _);
        Assert.Equal(OutageTracker.Change.OutageBegan, tracker.Report(false, T0.AddSeconds(4), out _));
        Assert.Equal(OutageTracker.Change.None, tracker.Report(false, T0.AddSeconds(6), out _));
        Assert.True(tracker.InOutage);
    }

    // Der erste Erfolg beendet den Ausfall; die Dauer reicht vom Beginn des Ausfalls bis dahin.
    [Fact]
    public void Erfolg_BeendetAusfall_MitDauer()
    {
        var tracker = new OutageTracker(2);
        tracker.Report(false, T0, out _);
        tracker.Report(false, T0.AddSeconds(2), out _);   // Ausfall beginnt bei +2 s
        var change = tracker.Report(true, T0.AddSeconds(12), out var duration);
        Assert.Equal(OutageTracker.Change.OutageEnded, change);
        Assert.Equal(TimeSpan.FromSeconds(10), duration);
        Assert.False(tracker.InOutage);
    }

    // Ein Erfolg zwischendurch setzt die Fehlerzählung zurück.
    [Fact]
    public void Erfolg_SetztFehlerzaehlerZurueck()
    {
        var tracker = new OutageTracker(3);
        tracker.Report(false, T0, out _);
        tracker.Report(false, T0.AddSeconds(2), out _);
        tracker.Report(true, T0.AddSeconds(4), out _);
        Assert.Equal(OutageTracker.Change.None, tracker.Report(false, T0.AddSeconds(6), out _));
        Assert.False(tracker.InOutage);
    }
}

/// <summary>Tests für <see cref="NetworkDiagnosis"/>: Die unterste fehlerhafte OSI-Schicht ist die Ursache.</summary>
public class NetworkDiagnosisTests
{
    private static NetworkSnapshot Snapshot(bool wlanConnected = true, bool? gateway = true, bool? internet = true, bool? dns = true) =>
        new([],
            [new WlanState("Adapter", wlanConnected, wlanConnected ? "Netz" : "", wlanConnected ? 80 : 0, 100, 100)],
            gateway is null ? null : new PingResult("192.168.0.1", gateway.Value, 2),
            internet is null ? null : new PingResult("1.1.1.1", internet.Value, 30),
            dns);

    [Fact]
    public void AllesOk_IstGesund()
    {
        var report = NetworkDiagnosis.Evaluate(Snapshot());
        Assert.True(report.Healthy);
        Assert.Contains("in Ordnung", report.Verdict);
    }

    // Kein Funk: Ursache auf Schicht 1–2, auch wenn die Pings darüber ebenfalls ausfallen würden.
    [Fact]
    public void WlanGetrennt_UrsacheSchicht12()
    {
        var report = NetworkDiagnosis.Evaluate(Snapshot(wlanConnected: false, gateway: false, internet: false, dns: false));
        Assert.False(report.Healthy);
        Assert.Contains("Schicht 1–2", report.Verdict);
    }

    // Funk steht, Router antwortet nicht: Schicht 3.
    [Fact]
    public void RouterAntwortetNicht_UrsacheSchicht3()
    {
        var report = NetworkDiagnosis.Evaluate(Snapshot(gateway: false, internet: false));
        Assert.Contains("Schicht 3", report.Verdict);
    }

    // Router ok, Internet nicht: Problem hinter dem Router.
    [Fact]
    public void InternetFehlt_UrsacheHinterRouter()
    {
        var report = NetworkDiagnosis.Evaluate(Snapshot(internet: false));
        Assert.Contains("hinter dem Router", report.Verdict);
    }

    // Nur DNS defekt: Schicht 7.
    [Fact]
    public void NurDnsDefekt_UrsacheSchicht7()
    {
        var report = NetworkDiagnosis.Evaluate(Snapshot(dns: false));
        Assert.Contains("Schicht 7", report.Verdict);
    }

    // Noch nicht gemessene Werte (null) dürfen keinen Fehlalarm auslösen.
    [Fact]
    public void NochNichtGemessen_KeinFehlalarm()
    {
        Assert.True(NetworkDiagnosis.Evaluate(Snapshot(gateway: null, internet: null, dns: null)).Healthy);
    }
}
