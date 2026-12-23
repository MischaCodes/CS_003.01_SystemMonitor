// Tests der Info-Texte: Jeder Abschnitt hat Überschrift und Text, Überschriften sind eindeutig,
// und jede Sensorart und Gerätegruppe aus den Tooltips kommt auch in der Info vor.
using SystemMonitor.Presentation;
using Xunit;

namespace SystemMonitor.Tests;

/// <summary>Tests für <see cref="InfoTexts"/>.</summary>
public class InfoTextsTests
{
    [Fact]
    public void Abschnitte_sind_vollstaendig_und_eindeutig()
    {
        var sections = InfoTexts.Sections();
        Assert.NotEmpty(sections);
        Assert.All(sections, s =>
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Heading));
            Assert.True(s.Text.Length > 20, s.Heading);
        });
        Assert.Equal(sections.Count, sections.Select(s => s.Heading).Distinct().Count());
    }

    [Fact]
    // Info und Tooltips teilen sich die Texte: Alle Sensorarten und Gerätegruppen sind in der Info erklärt.
    public void Alle_Sensorarten_und_Gruppen_kommen_vor()
    {
        var headings = InfoTexts.Sections().Select(s => s.Heading).ToList();
        Assert.All(Descriptions.Kinds.Keys, k => Assert.Contains($"Sensorart „{k}“", headings));
        Assert.All(Descriptions.DeviceGroups, g => Assert.Contains($"Gerätegruppe „{g.Title}“", headings));
    }
}
