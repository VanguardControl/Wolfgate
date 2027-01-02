#nullable enable
using Content.Client._WG.LoreBook;
using Content.Client.Guidebook;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.AsfArchive;

/// <summary>The furniture of the ASF's reading room opens the lore book when it is used.</summary>
[TestFixture]
public sealed class AsfArchiveFurnitureTest
{
    private static readonly string[] Furniture =
    [
        "WGAsfArchiveShelf",
        "WGAsfArchiveShelfFull",
        "WGAsfArchiveShelfGaps",
        "WGAsfArchiveStand",
    ];

    [Test]
    public async Task UsingAPieceOpensTheLoreBook()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var lore = client.System<WGLoreBookSystem>();
        var guidebook = client.System<GuidebookSystem>();
        var book = client.ResolveDependency<IUserInterfaceManager>().GetUIController<WGLoreBookUIController>();

        await client.WaitAssertion(() =>
        {
            foreach (var id in Furniture)
            {
                var piece = client.EntMan.Spawn(id, MapCoordinates.Nullspace);
                Assert.That(lore.TryGetEntityLore(piece, out var entry), $"{id} has no page in the lore book.");

                guidebook.FakeClientActivateInWorld(piece);
                Assert.That(book.Window?.Current?.Id, Is.EqualTo(entry.Id), $"using {id} didn't open its page.");

                book.Toggle();
                client.EntMan.DeleteEntity(piece);
            }
        });

        await pair.CleanReturnAsync();
    }
}
