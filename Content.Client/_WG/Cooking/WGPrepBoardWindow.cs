using System.Numerics;
using Content.Shared._WG.Cooking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using System.Linq;
using Robust.Client.Player;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Client.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.Cooking;

/// <summary>The prep board window: what lies on the board down the left, each with Chop and Take.</summary>
public sealed class WGPrepBoardWindow : DefaultWindow
{
    private static readonly Color ReadyColor = Color.FromHex("#6FCF6F");
    private static readonly Color MissingColor = Color.FromHex("#E0B04F");

    /// <summary>Put together: the first dish the board makes, or the one recipe named (and whether it is a kitchen recipe).</summary>
    public event Action<string?, bool>? OnAssemble;
    public event Action<NetEntity>? OnTake;
    public event Action<NetEntity, float, int>? OnChop;

    /// <summary>A round of kneading, rolling or whisking is done on an item, with its score.</summary>
    public event Action<NetEntity, WGBoardWork, float>? OnWork;

    private readonly BoxContainer _items;
    private readonly BoxContainer _recipes;
    private readonly Button _assemble;
    private readonly BoxContainer _main;
    private readonly WGMinigamePanel _work;

    public WGPrepBoardWindow()
    {
        Title = Loc.GetString("wg-prep-ui-title");
        MinSize = new Vector2(620, 420);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(6) };
        _main = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 10, VerticalExpand = true };

        var left = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 4 };
        left.AddChild(new Label { Text = Loc.GetString("wg-prep-ui-on-board"), StyleClasses = { "LabelHeading" } });
        _items = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        left.AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _items } });
        _main.AddChild(left);

        var right = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 4 };
        right.AddChild(new Label { Text = Loc.GetString("wg-prep-ui-recipes"), StyleClasses = { "LabelHeading" } });
        _recipes = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6 };
        right.AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _recipes } });
        _assemble = new Button { Text = Loc.GetString("wg-prep-ui-assemble"), StyleClasses = { "OpenBoth" } };
        _assemble.OnPressed += _ => OnAssemble?.Invoke(null, false);
        right.AddChild(_assemble);
        _main.AddChild(right);
        root.AddChild(_main);

        // Chopping, filleting, kneading, rolling and whisking: each a minigame shown in place of the lists.
        _work = new WGMinigamePanel();
        _work.OnLeft += ShowLists;
        root.AddChild(_work);

        Contents.AddChild(root);
    }

    private void ShowLists()
    {
        _work.Close();
        _main.Visible = true;
    }

    /// <summary>The minigame on show, if any.</summary>
    public WGMinigame? Working => _work.Game;

    /// <summary>Opens the minigame for kneading, rolling or whisking one thing on the board.</summary>
    public void StartWork(WGPrepItemView item, WGBoardWork work)
    {
        WGMinigame game = work switch
        {
            WGBoardWork.Knead => new WGKneadMinigame(),
            WGBoardWork.Roll => new WGRollMinigame(),
            _ => new WGWhiskMinigame(),
        };
        var key = work switch
        {
            WGBoardWork.Knead => "wg-knead-game",
            WGBoardWork.Roll => "wg-roll-game",
            _ => "wg-whisk-game",
        };
        var net = item.Entity;
        game.OnFinished += score =>
        {
            ShowLists();
            OnWork?.Invoke(net, work, score);
        };
        _main.Visible = false;
        _work.Open(game, Loc.GetString(key + "-title", ("item", item.Name)), Loc.GetString(key + "-hint"));
    }

    /// <summary>Opens the filleting minigame over a fish on the board; its score goes in as the cut's.</summary>
    private void StartFillet(WGPrepItemView item, int option)
    {
        var game = new WGFilletMinigame { Fish = WGMinigameArt.Icon(item.Prototype) };
        var net = item.Entity;
        game.OnFinished += score =>
        {
            ShowLists();
            OnChop?.Invoke(net, score, option);
        };
        _main.Visible = false;
        _work.Open(game, Loc.GetString("wg-fillet-game-title", ("item", item.Name)), Loc.GetString("wg-fillet-game-hint"));
    }

    /// <summary>Whether the chopping minigame is showing.</summary>
    public bool Chopping => _work.Game is WGChopMinigame;

    /// <summary>Opens the chopping minigame over one thing on the board, to cut it the <paramref name="option"/>th way.</summary>
    public void StartChop(WGPrepItemView item, IEntityManager entMan, int option = 0)
    {
        // A fish is filleted along a curve, in a minigame of its own.
        if (item.Fillet && option == 0)
        {
            StartFillet(item, option);
            return;
        }

        try
        {
            var title = option < item.Options.Count
                ? Loc.GetString("wg-chop-title-into", ("item", item.Name), ("result", item.Options[option]))
                : Loc.GetString("wg-chop-title", ("item", item.Name));
            // The minigame draws the ingredient itself, so it can cut it into pieces.
            var bounds = entMan.TryGetEntity(item.Entity, out var uid) ? SpriteBounds(uid.Value, entMan) : null;
            var game = new WGChopMinigame();
            game.Setup(WGMinigameArt.Icon(item.Prototype), bounds, option < item.OptionCuts.Count ? item.OptionCuts[option] : item.Cuts);
            var net = item.Entity;
            game.OnFinished += score =>
            {
                ShowLists();
                OnChop?.Invoke(net, score, option);
            };
            _main.Visible = false;
            _work.Open(game, title, Loc.GetString("wg-chop-hint"));
        }
        catch (Exception e)
        {
            // Never take the client down over the minigame; chop without it.
            Logger.GetSawmill("wg.cooking").Error($"Couldn't open the chopping minigame: {e}");
            ShowLists();
        }
    }

    /// <summary>Visible shapes already worked out, by sprite file and state.</summary>
    private static readonly Dictionary<string, UIBox2?> BoundsCache = new();

    /// <summary>The sprite's visible area as fractions of a frame, read from its PNG and cached.</summary>
    private static UIBox2? SpriteBounds(EntityUid uid, IEntityManager entMan)
    {
        // The first layer's own RSI, which may differ from the sprite's base one.
        if (!entMan.TryGetComponent<SpriteComponent>(uid, out var sprite) || sprite.AllLayers.FirstOrDefault() is not { } layer
            || layer.ActualRsi is not { } rsi || layer.RsiState.Name is not { } state)
            return null;

        var file = rsi.Path / $"{state}.png";
        var key = file.ToString();
        if (BoundsCache.TryGetValue(key, out var cached))
            return cached;

        UIBox2? bounds = null;
        try
        {
            using var stream = IoCManager.Resolve<IResourceCache>().ContentFileRead(file);
            using var image = Image.Load<Rgba32>(stream);
            var width = Math.Min(rsi.Size.X, image.Width);
            var height = Math.Min(rsi.Size.Y, image.Height);
            // The sandbox lets content read an image's pixels only through its span.
            var pixels = image.GetPixelSpan();
            int left = width, top = height, right = -1, bottom = -1;
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (pixels[y * image.Width + x].A < 26)
                        continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }

            if (right >= left)
                bounds = new UIBox2(left / (float) width, top / (float) height, (right + 1) / (float) width, (bottom + 1) / (float) height);
        }
        catch (Exception)
        {
            bounds = null;
        }

        BoundsCache[key] = bounds;
        return bounds;
    }

    /// <summary>
    /// Whether the player holds the knife, or the rolling pin, a job at the board needs. If not it says so at the
    /// cursor, so no round is played only for the server to refuse it.
    /// </summary>
    private static bool Holding(IEntityManager entMan, bool pin)
    {
        var tags = entMan.System<TagSystem>();
        var tools = entMan.System<SharedToolSystem>();
        if (IoCManager.Resolve<IPlayerManager>().LocalEntity is { } player
            && entMan.System<SharedHandsSystem>().EnumerateHeld(player)
                .Any(held => pin ? tools.HasQuality(held, WGBoardTools.Rolling) : tags.HasTag(held, WGBoardTools.Knife)))
            return true;

        entMan.System<SharedPopupSystem>().PopupCursor(Loc.GetString(pin ? "wg-work-need-pin" : "wg-cook-board-need-knife"));
        return false;
    }

    public void Update(WGPrepBoardState state, IEntityManager entMan)
    {
        _items.RemoveAllChildren();
        if (state.Items.Count == 0)
            _items.AddChild(new Label { Text = Loc.GetString("wg-prep-ui-empty"), StyleClasses = { "LabelSubText" } });

        foreach (var item in state.Items)
        {
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
            var view = new SpriteView { SetSize = new Vector2(32, 32) };
            if (entMan.TryGetEntity(item.Entity, out var uid))
                view.SetEntity(uid);
            row.AddChild(view);
            row.AddChild(new Label { Text = item.Name, HorizontalExpand = true, ClipText = true, VerticalAlignment = VAlignment.Center });
            // One Chop button for each way of cutting it, named for what it makes when there is a choice.
            for (var option = 0; item.Cuts > 0 && option < Math.Max(1, item.Options.Count); option++)
            {
                var text = item.Options.Count > 1
                    ? Loc.GetString("wg-prep-ui-chop-into", ("result", item.Options[option]))
                    : Loc.GetString("wg-prep-ui-chop");
                var tip = item.Options.Count > 0
                    ? Loc.GetString("wg-prep-ui-chop-into-tip", ("result", item.Options[option]))
                    : Loc.GetString("wg-prep-ui-chop-tip");
                var chop = new Button { Text = text, ToolTip = tip, ClipText = true, MaxWidth = 140 };
                var picked = item;
                var which = option;
                chop.OnPressed += _ =>
                {
                    if (Holding(entMan, false))
                        StartChop(picked, entMan, which);
                };
                row.AddChild(chop);
            }

            // And one for each kind of work it can be given by hand.
            foreach (var work in item.Works ?? new List<WGBoardWork>())
            {
                var key = work switch
                {
                    WGBoardWork.Knead => "wg-prep-ui-knead",
                    WGBoardWork.Roll => "wg-prep-ui-roll",
                    _ => "wg-prep-ui-whisk",
                };
                var button = new Button { Text = Loc.GetString(key), ToolTip = Loc.GetString(key + "-tip") };
                var worked = item;
                var which = work;
                button.OnPressed += _ =>
                {
                    if (which != WGBoardWork.Roll || Holding(entMan, true))
                        StartWork(worked, which);
                };
                row.AddChild(button);
            }

            var take = new Button { Text = Loc.GetString("wg-prep-ui-take") };
            var net = item.Entity;
            take.OnPressed += _ => OnTake?.Invoke(net);
            row.AddChild(take);
            _items.AddChild(row);
        }

        _recipes.RemoveAllChildren();
        var anyReady = false;
        if (state.Recipes.Count == 0)
            _recipes.AddChild(new Label { Text = Loc.GetString("wg-prep-ui-no-recipes"), StyleClasses = { "LabelSubText" } });

        foreach (var recipe in state.Recipes)
        {
            var ready = recipe.Missing.Count == 0;
            anyReady |= ready;
            var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
            var title = recipe.Unbaked ? Loc.GetString("wg-prep-ui-unbaked", ("dish", recipe.Name)) : recipe.Name;
            var heading = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
            heading.AddChild(new Label { Text = title, FontColorOverride = ready ? ReadyColor : null, HorizontalExpand = true, ClipText = true });
            // A dish that is ready can be asked for by name, when the board holds enough for more than one.
            if (ready && recipe.Recipe.Length > 0)
            {
                var make = new Button { Text = Loc.GetString("wg-prep-ui-make"), ToolTip = Loc.GetString("wg-prep-ui-make-tip", ("dish", recipe.Name)) };
                var picked = recipe;
                make.OnPressed += _ => OnAssemble?.Invoke(picked.Recipe, picked.Kitchen);
                heading.AddChild(make);
            }

            box.AddChild(heading);
            if (recipe.Have.Count > 0)
                box.AddChild(new Label { Text = Loc.GetString("wg-prep-ui-have", ("items", string.Join(", ", recipe.Have))), StyleClasses = { "LabelSubText" } });
            if (!ready)
                box.AddChild(new Label { Text = Loc.GetString("wg-prep-ui-missing", ("items", string.Join(", ", recipe.Missing))), FontColorOverride = MissingColor });
            else
                box.AddChild(new Label { Text = Loc.GetString(recipe.Unbaked ? "wg-prep-ui-ready-cook" : "wg-prep-ui-ready"), StyleClasses = { "LabelSubText" } });
            _recipes.AddChild(box);
        }

        _assemble.Disabled = !anyReady;
    }
}
