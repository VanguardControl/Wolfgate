using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._WG.Companies;
using Content.Server._WG.Companies;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Companies;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.Companies;

public sealed partial class WGCompanyTest
{
    /// <summary>Ranks branch, each branch is run from above, and the server refuses a parent outside the editor's branch.</summary>
    [Test]
    public async Task RanksBranchAndRefuseBadParents()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var companies = server.System<WGCompanySystem>();
        var client = pair.Client.System<WGCompanyClientSystem>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var owner = pair.Player!;
        var original = (HumanoidCharacterProfile) preferences.GetPreferences(owner.UserId).SelectedCharacter;
        var slot = preferences.GetPreferences(owner.UserId).SelectedCharacterIndex;
        var officer = (await server.AddDummySessions(1)).Single();
        int? id = null;
        try
        {
            await WaitFor(() => companies.Loaded && officer.Status == SessionStatus.InGame && preferences.HavePreferencesLoaded(officer));
            await server.WaitPost(() =>
            {
                preferences.SetProfile(owner.UserId, slot, original.WithName("Ada Owner").WithBankBalance(10000)).Wait();
                var prefs = preferences.GetPreferences(officer.UserId);
                preferences.SetProfile(officer.UserId, prefs.SelectedCharacterIndex,
                    ((HumanoidCharacterProfile) prefs.SelectedCharacter).WithName("Bo Officer")).Wait();
            });

            await RequestAs(owner, new(WGCompanyAction.Create) { Name = "Branch Works", Tag = "TREE" });
            await server.WaitPost(() => id = companies.FindCompany("TREE"));
            Assert.That(id, Is.Not.Null);
            var ranks = await Ranks();
            var (top, member, recruit) = (ranks["Officer"], ranks["Member"], ranks["Recruit"]);
            Assert.Multiple(() =>
            {
                Assert.That(top.ParentId, Is.Null);
                Assert.That(member.ParentId, Is.EqualTo(top.Id), "A new company's ranks are one line.");
                Assert.That(recruit.ParentId, Is.EqualTo(member.Id));
            });

            await RequestAs(owner, Edit(top, permissions: top.Permissions | WGCompanyPermissions.EditRanks));
            await RequestAs(owner, new(WGCompanyAction.Invite) { CompanyId = id!.Value, TargetUser = officer.UserId });
            await RequestAs(officer, new(WGCompanyAction.AcceptInvite) { CompanyId = id.Value });
            await Ranks();
            var bo = client.State!.Own!.Members.Single(entry => entry.Name == "Bo Officer");
            await RequestAs(owner, new(WGCompanyAction.SetMemberRank) { CompanyId = id.Value, Target = bo.Profile, RankId = top.Id });
            await RequestAs(owner, Add("Engineer", 0));
            var engineer = (await Ranks())["Engineer"];
            await RequestAs(owner, Add("Mechanic", engineer.Id));
            var mechanic = (await Ranks())["Mechanic"];
            Assert.Multiple(() =>
            {
                Assert.That(engineer.ParentId, Is.Null);
                Assert.That(mechanic.ParentId, Is.EqualTo(engineer.Id));
                Assert.That(client.State!.Own!.Ranks[^1].Title, Is.EqualTo("Recruit"), "A second branch doesn't change where new members start.");
            });

            // Everything an officer may not do, from an unmodified window or not.
            await RequestAs(officer, Edit(mechanic, "Hijacked"));
            await RequestAs(officer, Edit(recruit, parent: engineer.Id));
            await RequestAs(officer, Edit(recruit, parent: 0));
            await RequestAs(officer, Edit(member, parent: recruit.Id));
            await RequestAs(officer, Edit(member, parent: member.Id));
            await RequestAs(officer, Edit(member, parent: int.MaxValue));
            await RequestAs(officer, Edit(top, "Self made"));
            await RequestAs(officer, Add("Mole", engineer.Id));
            await RequestAs(officer, Add("Rival", 0));
            await RequestAs(officer, new(WGCompanyAction.RemoveRank) { CompanyId = id.Value, RankId = mechanic.Id });
            await RequestAs(owner, Edit(top, parent: recruit.Id));
            await RequestAs(owner, Edit(top, parent: int.MaxValue));
            ranks = await Ranks();
            Assert.Multiple(() =>
            {
                Assert.That(ranks.Keys, Is.EquivalentTo(new[] { "Officer", "Member", "Recruit", "Engineer", "Mechanic" }));
                Assert.That(ranks["Officer"].ParentId, Is.Null);
                Assert.That(ranks["Member"].ParentId, Is.EqualTo(top.Id));
                Assert.That(ranks["Recruit"].ParentId, Is.EqualTo(member.Id));
                Assert.That(ranks["Mechanic"].ParentId, Is.EqualTo(engineer.Id));
            });

            // Within the branch it all works, and a removed rank's branch moves up to its parent.
            await RequestAs(officer, Add("Cadet", recruit.Id));
            await RequestAs(officer, new(WGCompanyAction.RemoveRank) { CompanyId = id.Value, RankId = member.Id });
            await CheckBranch();
            await Run(() => companies.Reload());
            await CheckBranch();
            await RequestAs(officer, Edit(recruit, "Rookie"));
            Assert.That((await Ranks()).Keys, Does.Contain("Rookie"), "The officer still manages the rank that moved up.");

            await pair.Client.WaitAssertion(() =>
            {
                var own = client.State!.Own!;
                var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
                var tree = new WGCompanyRankTree();
                ui.RootControl.AddChild(tree);
                tree.Show(own, -own.Id);
                tree.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
                tree.Arrange(UIBox2.FromDimensions(Vector2.Zero, tree.DesiredSize));
                var places = tree.Children.Select(child => child.Position).ToArray();
                Assert.That(places, Has.Length.EqualTo(own.Ranks.Length + 1), "The owner and every rank has a button.");
                Assert.That(places, Is.Unique);
                tree.Orphan();
            });

            async Task CheckBranch()
            {
                var now = await Ranks();
                Assert.Multiple(() =>
                {
                    Assert.That(now.Keys, Does.Not.Contain("Member"));
                    Assert.That(now["Recruit"].ParentId, Is.EqualTo(top.Id));
                    Assert.That(now["Cadet"].ParentId, Is.EqualTo(recruit.Id));
                    Assert.That(now["Mechanic"].ParentId, Is.EqualTo(engineer.Id));
                });
            }
        }
        finally
        {
            if (id is { } left)
                await server.WaitPost(() => companies.AdminDisband(left));
            await Run(() => companies.Flush());
            await server.WaitPost(() => preferences.SetProfile(owner.UserId, slot, original).Wait());
            await server.RemoveAllDummySessions();
        }
        await pair.CleanReturnAsync();

        WGCompanyRequest Edit(WGCompanyRank rank, string name = null, WGCompanyPermissions? permissions = null, int? parent = null) =>
            new(WGCompanyAction.UpsertRank)
            {
                CompanyId = id!.Value, RankId = rank.Id, ParentId = parent, Name = name ?? rank.Title, BaseJob = rank.BaseJob,
                Permissions = permissions ?? rank.Permissions,
            };

        WGCompanyRequest Add(string name, int parent) =>
            new(WGCompanyAction.UpsertRank) { CompanyId = id!.Value, ParentId = parent, Name = name, BaseJob = "Contractor" };

        // The ranks by title, as the owner's client gets them.
        async Task<Dictionary<string, WGCompanyRank>> Ranks()
        {
            await RequestAs(owner, new(WGCompanyAction.Refresh));
            await pair.RunTicksSync(5);
            Dictionary<string, WGCompanyRank> result = null;
            await pair.Client.WaitPost(() => result = client.State?.Own?.Ranks.ToDictionary(rank => rank.Title));
            Assert.That(result, Is.Not.Null);
            return result;
        }

        async Task RequestAs(ICommonSession player, WGCompanyRequest request)
        {
            await pair.RunTicksSync(pair.SecondsToTicks(0.25f));
            await Run(() => companies.HandleRequest(request, player));
            await Run(() => companies.Flush());
        }

        // Server tasks continue on the server thread, so they only finish while ticks run.
        async Task Run(Func<Task> start)
        {
            Task task = null;
            await server.WaitPost(() => task = start());
            for (var i = 0; i < 600 && !task.IsCompleted; i++)
            {
                await pair.RunTicksSync(1);
                await Task.Delay(5);
            }
            Assert.That(task.IsCompleted, Is.True, "Server task timed out.");
            await task;
        }

        async Task WaitFor(Func<bool> condition)
        {
            var done = false;
            for (var i = 0; i < 600 && !done; i++)
            {
                await server.WaitPost(() => done = condition());
                if (!done)
                {
                    await pair.RunTicksSync(1);
                    await Task.Delay(10);
                }
            }
            Assert.That(done, Is.True);
        }
    }
}
