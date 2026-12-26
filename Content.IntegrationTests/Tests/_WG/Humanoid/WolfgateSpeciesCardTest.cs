using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Humanoid;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Humanoid;

[TestFixture]
[TestOf(typeof(WolfgateSpeciesCard))]
public sealed class WolfgateSpeciesCardTest : GameTest
{
    /// <summary>Every playable race's text fits its card, and a card grows only for a text that needs it.</summary>
    [TestCase(0.75f)]
    [TestCase(1f)]
    [TestCase(1.25f)]
    [TestCase(1.5f)]
    [TestCase(2f)]
    public async Task TextFits(float scale)
    {
        await OverrideCVar(Side.Client, CVars.DisplayUIScale, scale);

        await Client.WaitAssertion(() =>
        {
            var root = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot;
            var cut = new List<string>();
            var tall = 0;
            var species = CProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart).ToList();
            foreach (var race in species)
            {
                var card = new WolfgateSpeciesCard(race.ID, Loc.GetString(race.Name), WolfgateSpeciesPicker.Summary(race),
                    new Control { SetSize = WolfgateSpeciesCard.PreviewBox }, true);
                root.AddChild(card);
                Assert.That(card.UIScale, Is.EqualTo(scale).Within(0.001f), "The test's window has another scale.");

                card.Measure(new Vector2(WolfgateSpeciesCard.CardWidth, float.PositiveInfinity));
                card.Arrange(UIBox2.FromDimensions(Vector2.Zero, card.DesiredSize));
                Assert.That(card.Size.Y, Is.GreaterThanOrEqualTo(WolfgateSpeciesCard.CardHeight), race.ID);
                if (card.Size.Y > WolfgateSpeciesCard.CardHeight)
                    tall++;

                var summary = Descendants(card).OfType<RichTextLabel>().Single();
                var room = summary.Size;
                var bottom = summary.GlobalPosition.Y + room.Y;
                summary.Measure(new Vector2(room.X, float.PositiveInfinity));
                if (summary.DesiredSize.Y > room.Y + 0.5f || bottom > card.GlobalPosition.Y + card.Size.Y)
                    cut.Add($"{race.ID} needs {summary.DesiredSize.Y}, has {room.Y}");

                card.Orphan();
            }

            Assert.That(cut, Is.Empty, "These texts are cut off.");
            Assert.That(tall, Is.LessThan(species.Count / 2), "Most cards had to grow: raise CardHeight or shorten the texts.");
        });
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }
}
