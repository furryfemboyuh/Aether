#if HAVE_GAME
using Aether.Client;
using Aether.Runtime.Modules;

namespace Aether.Tests.Client;

/// <summary>Checks every shipped module's metadata without running Unity: only constructors execute.</summary>
public class ModuleCatalogTests
{
    private static readonly List<Module> Modules = ClientBootstrap.DiscoverModules(typeof(ClientBootstrap).Assembly);

    [Fact]
    public void Discovery_finds_the_shipped_modules()
    {
        var names = Modules.Select(m => m.Name).ToList();
        foreach (var expected in new[] { "Theme", "Menu Layout", "Animations", "HUD Layout", "Notifications", "FPS Counter", "Crosshair",
                     "Performance Stats", "Graphics Tuner", "Hand Trails", "Clock", "Session Timer", "Room Info", "Startup", "WASD" })
            Assert.Contains(expected, names);
    }

    [Fact]
    public void Every_module_has_a_name_description_and_valid_category()
    {
        Assert.All(Modules, m =>
        {
            Assert.False(string.IsNullOrWhiteSpace(m.Name));
            Assert.False(string.IsNullOrWhiteSpace(m.Description));
            Assert.True(m.Description.Length <= 70, $"{m.Name}: description must fit one line of a card");
            Assert.True(Enum.IsDefined(typeof(Category), m.Category));
        });
    }

    [Fact]
    public void Screenshot_and_quit_are_buttons_and_misc_holds_quit_and_the_clicker()
    {
        Assert.True(Modules.Single(m => m.Name == "Screenshot").IsAction);
        Assert.True(Modules.Single(m => m.Name == "Quit Game").IsAction);
        Assert.False(Modules.Single(m => m.Name == "PC Button Clicker").IsAction);
        Assert.Equal(Category.Misc, Modules.Single(m => m.Name == "Quit Game").Category);
        Assert.Equal(Category.Misc, Modules.Single(m => m.Name == "PC Button Clicker").Category);
    }

    [Fact]
    public void First_person_has_a_field_of_view_slider()
    {
        var fov = Assert.IsType<FloatSetting>(Modules.Single(m => m.Name == "First Person").Settings.Single(s => s.Key == "fov"));
        Assert.Equal(90f, fov.Value);
        Assert.Equal(30f, fov.Min);
        Assert.Equal(140f, fov.Max);
    }

    [Fact]
    public void Module_names_are_unique()
        => Assert.Equal(Modules.Count, Modules.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());

    [Fact]
    public void Setting_keys_are_unique_within_each_module_and_labelled()
    {
        Assert.All(Modules, m =>
        {
            Assert.Equal(m.Settings.Count, m.Settings.Select(s => s.Key).Distinct().Count());
            Assert.All(m.Settings, s => Assert.False(string.IsNullOrWhiteSpace(s.Label)));
        });
    }

    [Fact]
    public void No_module_sits_in_a_gameplay_affecting_category()
    {
        // World is reserved; shipping something there needs a deliberate decision.
        // Movement modules are allowed; MovementRulesTests checks they are properly structured.
        Assert.DoesNotContain(Modules, m => m.Category == Category.World);
    }

    [Fact]
    public void Default_keybinds_do_not_collide()
    {
        var bound = Modules.Where(m => m.DefaultKeybind.Length > 0).Select(m => m.DefaultKeybind).ToList();
        Assert.Equal(bound.Count, bound.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain("RightShift", bound);
    }

    [Fact]
    public void Registering_all_modules_and_round_tripping_a_profile_keeps_every_setting()
    {
        var runtime = new Aether.Runtime.AetherRuntime("0.1.0", "1");
        var profile = runtime.CaptureProfile("x");
        foreach (var m in Modules)
        {
            var state = new Aether.Shared.Models.ModuleState();
            foreach (var s in m.Settings) state.Settings[s.Key] = s.Save();
            profile.Modules[m.Name] = state;
        }
        var json = Aether.Shared.AetherJson.Serialize(profile);
        var back = Aether.Shared.AetherJson.Deserialize<Aether.Shared.Models.Profile>(json);
        Assert.All(Modules, m => Assert.Equal(m.Settings.Count, back.Modules[m.Name].Settings.Count));
    }
}
#endif
