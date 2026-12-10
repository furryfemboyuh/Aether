#if HAVE_GAME
using Aether.Client.Modules;

namespace Unity.Cinemachine.Fake { public sealed class Brain { } }
namespace Cinemachine.Fake { public sealed class OldBrain { } }
namespace Somewhere.Else { public sealed class CinemachineLookalike { } public sealed class Camera { } }
public sealed class GorillaCameraFollow { }

namespace Aether.Tests.Client
{
    public class FirstPersonTests
    {
        [Theory]
        [InlineData(typeof(Unity.Cinemachine.Fake.Brain), true)]
        [InlineData(typeof(Cinemachine.Fake.OldBrain), true)]
        [InlineData(typeof(Somewhere.Else.CinemachineLookalike), false)]
        [InlineData(typeof(Somewhere.Else.Camera), false)]
        [InlineData(typeof(GorillaCameraFollow), true)]
        public void Only_cinemachine_and_the_games_camera_follow_are_switched_off(Type type, bool expected)
            => Assert.Equal(expected, FirstPersonLogic.ShouldSwitchOff(type));
    }
}
#endif
