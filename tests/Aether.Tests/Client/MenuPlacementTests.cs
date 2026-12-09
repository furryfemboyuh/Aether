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
    public void The_menu_comes_out_of_the_side_of_the_palm_that_faces_you()
    {
        Assert.Equal(Vector3.right, MenuAnchor.PalmFacing(Vector3.right, new Vector3(0.9f, 0.1f, 0f)));
        Assert.Equal(Vector3.left, MenuAnchor.PalmFacing(Vector3.right, new Vector3(-0.9f, 0.1f, 0f)));
    }
}
#endif
