using System.Numerics;
using Content.Client.Eui;
using Content.Shared._WG.Proteans;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.Proteans;

/// <summary>A Protean asking to be worn or to bind on.</summary>
[UsedImplicitly]
public sealed class WGProteanAskEui : BaseEui
{
    private readonly DefaultWindow _window;
    private readonly RichTextLabel _body;
    private readonly Button _accept;
    private readonly Button _decline;

    public WGProteanAskEui()
    {
        _body = new RichTextLabel { MaxWidth = 380 };
        _accept = new Button();
        _decline = new Button();
        _window = new DefaultWindow { MinSize = new Vector2(400, 0) };
        _window.Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 10,
            Children =
            {
                _body,
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    Align = BoxContainer.AlignMode.Center,
                    SeparationOverride = 20,
                    Children = { _accept, _decline },
                },
            },
        });

        _accept.OnPressed += _ => Answer(true);
        _decline.OnPressed += _ => Answer(false);
        _window.OnClose += () => SendMessage(new WGProteanAskEuiMessage(false));
    }

    private void Answer(bool accepted)
    {
        SendMessage(new WGProteanAskEuiMessage(accepted));
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not WGProteanAskEuiState ask)
            return;

        _window.Title = ask.Title;
        _body.SetMessage(ask.Body);
        _accept.Text = ask.Accept;
        _decline.Text = ask.Decline;
    }

    public override void Opened()
    {
        IoCManager.Resolve<IClyde>().RequestWindowAttention();
        _window.OpenCentered();
    }

    public override void Closed()
    {
        _window.Close();
    }
}
