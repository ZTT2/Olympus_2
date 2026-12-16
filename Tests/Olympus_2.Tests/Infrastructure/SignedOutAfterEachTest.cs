using System.Reflection;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;
using Xunit.v3;

[assembly: SignedOutAfterEachTest]

namespace Olympus_2.Tests.Infrastructure;

/// <summary>
///     Closes the windows a test left open (<see cref="WindowsLeftOpen"/>), then signs out. The run order is random, so a test
///     that left an account signed in could change the result of whichever test happened to run next (one that expects nobody,
///     or an administrator, to be signed in). One hook for both: a window that closes may still save for the signed-in account.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class SignedOutAfterEachTestAttribute : BeforeAfterTestAttribute
{
    public override void Before(MethodInfo methodUnderTest, IXunitTest test) => WindowsLeftOpen.BeforeTest();

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        WindowsLeftOpen.AfterTest(test.TestCase.TestMethod?.TestClass.Class ?? methodUnderTest.DeclaringType!);
        GlobalConfig.currentUser = null;
    }
}
