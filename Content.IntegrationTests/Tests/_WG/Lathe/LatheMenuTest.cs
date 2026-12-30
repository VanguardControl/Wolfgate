#nullable enable
using Content.Client.Lathe.UI;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._WG.Lathe;

/// <summary>The lathe window's checkboxes are clicked where they are drawn.</summary>
[TestFixture]
[TestOf(typeof(LatheMenu))]
public sealed class LatheMenuTest
{
    /// <summary>Report 3168: each checkbox stretched over half the row, so a click well away from it ticked it.</summary>
    [Test]
    public async Task CheckboxesTakeOnlyTheirOwnWidthTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        LatheMenu menu = default!;

        await client.WaitPost(() =>
        {
            menu = new LatheMenu();
            menu.OpenCentered();
        });
        await client.WaitRunTicks(3);

        await client.WaitAssertion(() =>
        {
            foreach (var name in new[] { "LoopCheckbox", "SkipCheckbox" })
            {
                var box = menu.FindControl<CheckBox>(name);
                Assert.That(box.DesiredSize.X, Is.GreaterThan(0f), $"{name} was never laid out");
                Assert.That(box.Size.X, Is.LessThanOrEqualTo(box.DesiredSize.X + 0.5f), name);
            }

            menu.Close();
        });

        await pair.CleanReturnAsync();
    }
}
