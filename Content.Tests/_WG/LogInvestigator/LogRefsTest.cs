using System.Text.Json;
using Content.Server.Database;
using NUnit.Framework;

namespace Content.Tests._WG.LogInvestigator;

/// <summary>Reading the entities a log's JSON names, whatever type its values came in as.</summary>
[TestFixture]
[TestOf(typeof(ServerDbBase))]
public sealed class LogRefsTest
{
    [Test]
    public void StringIdsAndPositionsDoNotThrow()
    {
        using var json = JsonDocument.Parse("""
            {
              "user": { "id": 42, "name": "Ava" },
              "server": { "id": "1786920", "name": "research server" },
              "odd": { "id": "not a number" },
              "wgPos": {
                "user": { "map": 3, "grid": "7", "x": 1.5, "y": "oops" },
                "server": { "map": "bad", "x": 2 }
              }
            }
            """);

        var refs = ServerDbBase.LogRefs(json);

        Assert.That(refs, Has.Length.EqualTo(2), "A string id that holds a number is read; one that doesn't is skipped.");
        Assert.Multiple(() =>
        {
            Assert.That(refs[0].Id, Is.EqualTo(42));
            Assert.That(refs[0].Map, Is.EqualTo(3));
            Assert.That(refs[0].Grid, Is.EqualTo(7));
            Assert.That(refs[0].X, Is.EqualTo(1.5f));
            Assert.That(refs[0].Y, Is.Null);
            Assert.That(refs[1].Id, Is.EqualTo(1786920));
            Assert.That(refs[1].Map, Is.Null);
            Assert.That(refs[1].X, Is.EqualTo(2f));
        });
    }
}
