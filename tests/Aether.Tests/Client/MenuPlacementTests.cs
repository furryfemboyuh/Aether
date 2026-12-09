#if HAVE_GAME
using Aether.Client.VR;
using UnityEngine;

namespace Aether.Tests.Client;

[Collection("MenuPrefs")]
public class MenuPlacementTests : IDisposable
{
    public void Dispose() => MenuPrefs.Reset();

    [Fact]
    public void The_handheld_options_come_after_the_original_three()
        => Assert.Equal(new[] { "Left hand", "Right hand", "Floating", "Handheld left", "Handheld right" }, MenuPrefs.AttachOptions);

    [Theory]
    [InlineData("Left hand", false)]
    [InlineData("Right hand", true)]
    [InlineData("Floating", false)]
    [InlineData("Handheld left", false)]
    [InlineData("Handheld right", true)]
    public void You_point_with_the_hand_that_is_not_holding_the_menu(string attach, bool pointerIsLeft)
    {
        MenuPrefs.Attach = attach;
        Assert.Equal(pointerIsLeft, MenuPrefs.PointerIsLeft);
    }

    [Theory]
    [InlineData("Handheld left", true)]
    [InlineData("Handheld right", true)]
    [InlineData("Left hand", false)]
    [InlineData("Floating", false)]
    public void Only_the_handheld_options_are_handheld(string attach, bool handheld)
    {
        MenuPrefs.Attach = attach;
        Assert.Equal(handheld, MenuPrefs.Handheld);
    }

    [Fact]
    public void The_menu_faces_out_of_each_palm()
    {
        Assert.Equal(Vector3.right, MenuAnchor.PalmNormal(Vector3.right, left: true));
        Assert.Equal(Vector3.left, MenuAnchor.PalmNormal(Vector3.right, left: false));
    }

    [Fact]
    public void Hold_to_open_is_off_by_default()
    {
        MenuPrefs.HoldToOpen = true;
        MenuPrefs.Reset();
        Assert.False(MenuPrefs.HoldToOpen);
    }
}

public class MenuButtonTests
{
    [Fact]
    public void A_press_toggles()
    {
        var button = new MenuButton();
        Assert.Equal(MenuButtonAction.Toggle, button.Update(held: true, holdToOpen: false));
        Assert.Equal(MenuButtonAction.None, button.Update(true, false));
        Assert.Equal(MenuButtonAction.None, button.Update(false, false));
        Assert.Equal(MenuButtonAction.Toggle, button.Update(true, false));
    }

    [Fact]
    public void Hold_to_open_opens_on_press_and_closes_on_release()
    {
        var button = new MenuButton();
        Assert.Equal(MenuButtonAction.Open, button.Update(true, holdToOpen: true));
        Assert.Equal(MenuButtonAction.None, button.Update(true, true));
        Assert.Equal(MenuButtonAction.Close, button.Update(false, true));
        Assert.Equal(MenuButtonAction.None, button.Update(false, true));
    }

    [Fact]
    public void Nothing_happens_while_the_button_is_up()
    {
        var button = new MenuButton();
        Assert.Equal(MenuButtonAction.None, button.Update(false, false));
        Assert.Equal(MenuButtonAction.None, button.Update(false, true));
    }
}
#endif
