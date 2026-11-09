using System.Reflection;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;
using Xunit.v3;

[assembly: SignedOutAfterEachTest]

namespace Olympus_2.Tests.Infrastructure;

/// <summary>
///     Signs out after every test. The run order is random, so a test that left an account signed in could change the
///     result of whichever test happened to run next (one that expects nobody, or an administrator, to be signed in).
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class SignedOutAfterEachTestAttribute : BeforeAfterTestAttribute
{
    public override void After(MethodInfo methodUnderTest, IXunitTest test) => GlobalConfig.currentUser = null;
}
