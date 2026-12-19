using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration.StoredBytes;

/// <summary>
/// WP-62 characterisation: every UserManager write path stores the same bytes after the move to the Db helpers. The
/// expected text was recorded on the code before the move (private <c>Db(string?)</c>: blank text is NULL, the rest trimmed).
/// </summary>
public class UserManagerStoredBytesTests
{
    /// <summary>Recorded on the code before WP-62 (the old write path).</summary>
    private const string AddingUpdatingAndStored = """
        -- Users
        ID=integer:2
        FirstName=text:'Ada'
        LastName=null:NULL
        Username=text:'wp62.user'
        Password=text:'xxxxxx-xxxxxx$xxxx$xxxxxxxxxxxxxxxxxxxxxx==$xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx='
        PasswordResetFlag=integer:1
        AccessLevel=integer:1
        Title=null:NULL
        Role=text:'Physicist'
        Photopath=null:NULL
        AddressLine1=null:NULL
        AddressLine2=null:NULL
        City=null:NULL
        State=null:NULL
        ZIP=null:NULL
        OfficeNumber=text:'12'
        Email=null:NULL
        Phone=text:'555-0100'
        LastLoggedIn=null:NULL
        CanEnterDailyQc=integer:0
        SupervisorID=null:NULL
        SuspendedDate=null:NULL
        ActiveUntil=null:NULL
        SeniorReviewer=integer:0
        PermissionOverrides=null:NULL
        ClientModalities=null:NULL
        Language=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- Users
        ID=integer:2
        FirstName=text:'Ada'
        LastName=text:'Lovelace'
        Username=text:'wp62.user'
        Password=text:'xxxxxx-xxxxxx$xxxx$xxxxxxxxxxxxxxxxxxxxxx==$xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx='
        PasswordResetFlag=integer:1
        AccessLevel=integer:1
        Title=text:'Dr'
        Role=null:NULL
        Photopath=null:NULL
        AddressLine1=null:NULL
        AddressLine2=null:NULL
        City=null:NULL
        State=null:NULL
        ZIP=null:NULL
        OfficeNumber=text:'12'
        Email=null:NULL
        Phone=text:'555-0100'
        LastLoggedIn=null:NULL
        CanEnterDailyQc=integer:0
        SupervisorID=null:NULL
        SuspendedDate=null:NULL
        ActiveUntil=null:NULL
        SeniorReviewer=integer:0
        PermissionOverrides=null:NULL
        ClientModalities=null:NULL
        Language=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- Users
        ID=integer:2
        FirstName=text:'Ada'
        LastName=text:'Lovelace'
        Username=text:'wp62.user'
        Password=text:'xxxxxx-xxxxxx$xxxx$xxxxxxxxxxxxxxxxxxxxxx==$xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx='
        PasswordResetFlag=integer:0
        AccessLevel=integer:1
        Title=text:'Dr'
        Role=null:NULL
        Photopath=null:NULL
        AddressLine1=null:NULL
        AddressLine2=null:NULL
        City=null:NULL
        State=null:NULL
        ZIP=null:NULL
        OfficeNumber=text:'12'
        Email=null:NULL
        Phone=text:'555-0100'
        LastLoggedIn=text:'9999-99-99T99:99:99.9999999Z'
        CanEnterDailyQc=integer:0
        SupervisorID=null:NULL
        SuspendedDate=null:NULL
        ActiveUntil=null:NULL
        SeniorReviewer=integer:0
        PermissionOverrides=null:NULL
        ClientModalities=null:NULL
        Language=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- Users
        ID=integer:2
        FirstName=text:'Ada'
        LastName=text:'Lovelace'
        Username=text:'wp62.user'
        Password=text:'xxxxxx-xxxxxx$xxxx$xxxxxxxxxxxxxxxxxxxxxx==$xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx='
        PasswordResetFlag=integer:0
        AccessLevel=integer:1
        Title=text:'Dr'
        Role=null:NULL
        Photopath=null:NULL
        AddressLine1=null:NULL
        AddressLine2=null:NULL
        City=null:NULL
        State=null:NULL
        ZIP=null:NULL
        OfficeNumber=text:'12'
        Email=null:NULL
        Phone=text:'555-0100'
        LastLoggedIn=text:'9999-99-99T99:99:99.9999999Z'
        CanEnterDailyQc=integer:0
        SupervisorID=null:NULL
        SuspendedDate=null:NULL
        ActiveUntil=null:NULL
        SeniorReviewer=integer:0
        PermissionOverrides=null:NULL
        ClientModalities=null:NULL
        Language=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:1
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Created'
        Field=null:NULL
        OldValue=null:NULL
        NewValue=text:'wp62.user, Physicist'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:2
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'LastName'
        OldValue=null:NULL
        NewValue=text:'Lovelace'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:3
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'Title'
        OldValue=null:NULL
        NewValue=text:'Dr'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:4
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'Role'
        OldValue=text:'Physicist'
        NewValue=null:NULL
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:5
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'Email'
        OldValue=null:NULL
        NewValue=text:' '
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:6
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'Password'
        OldValue=null:NULL
        NewValue=text:'Reset for wp62.user, new password required at next sign-in'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:7
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'wp62.user'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'Password'
        OldValue=null:NULL
        NewValue=text:'Changed for wp62.user with the current password'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'

        """;

    [Fact]
    public void Adding_updating_and_signing_in_an_account_store_the_same_bytes()
    {
        using var db = TestDatabase.Create();
        var id = UserManager.AddUser(new User
        {
            Username = "  wp62.user ", FirstName = " Ada ", LastName = "   ", Title = "", Role = "Physicist", OfficeNumber = " 12 ",
            EMail = null, PhoneNumber = "555-0100", AccessLevel = AccessLevels.Physicist, PasswordResetRequired = true
        }, "first-pass");
        var stored = StoredRows.Dump("Users", $"ID = {id}", clock: ["LastLoggedIn"], opaque: ["Password"]);

        var user = UserManager.GetUser(id)!;
        user.LastName = "Lovelace";
        user.Title = "  Dr ";
        user.EMail = " ";
        user.Role = null;
        UserManager.UpdateUser(user);
        stored += StoredRows.Dump("Users", $"ID = {id}", clock: ["LastLoggedIn"], opaque: ["Password"]);

        UserManager.SetPassword(id, "second-pass", requireChange: true);
        UserManager.ChangePassword(id, "second-pass", "third-pass");
        Assert.NotNull(UserManager.Authenticate("wp62.user", "third-pass"));
        stored += StoredRows.Dump("Users", $"ID = {id}", clock: ["LastLoggedIn"], opaque: ["Password"]);

        DeleteChecks.Run(db, $"UPDATE Users SET Password = 'plain-pass' WHERE ID = {id}");
        Assert.Equal(1, UserManager.UpgradeStoredPasswords());
        Assert.NotNull(UserManager.Authenticate("wp62.user", "plain-pass", recordSignIn: false));
        stored += StoredRows.Dump("Users", $"ID = {id}", clock: ["LastLoggedIn"], opaque: ["Password"]);

        StoredRows.Same(AddingUpdatingAndStored, stored + StoredRows.Audit("User", id));
    }

    /// <summary>Recorded on the code before WP-62 (the old write path).</summary>
    private const string SavingANewStored = """
        -- Users
        ID=integer:2
        FirstName=text:'Client'
        LastName=text:'Ent'
        Username=text:'wp62.client'
        Password=text:'xxxxxx-xxxxxx$xxxx$xxxxxxxxxxxxxxxxxxxxxx==$xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx='
        PasswordResetFlag=integer:0
        AccessLevel=integer:2
        Title=null:NULL
        Role=null:NULL
        Photopath=null:NULL
        AddressLine1=null:NULL
        AddressLine2=null:NULL
        City=null:NULL
        State=null:NULL
        ZIP=null:NULL
        OfficeNumber=null:NULL
        Email=null:NULL
        Phone=text:'555'
        LastLoggedIn=null:NULL
        CanEnterDailyQc=integer:0
        SupervisorID=null:NULL
        SuspendedDate=null:NULL
        ActiveUntil=null:NULL
        SeniorReviewer=integer:0
        PermissionOverrides=null:NULL
        ClientModalities=null:NULL
        Language=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:3
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Created'
        Field=null:NULL
        OldValue=null:NULL
        NewValue=text:'wp62.client, Client'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:4
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'ClientSites'
        OldValue=text:''
        NewValue=text:'Test Hospital'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:5
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'FirstName'
        OldValue=text:'Cli'
        NewValue=text:' Client '
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:6
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'LastName'
        OldValue=text:'Ent'
        NewValue=text:' Ent '
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:7
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'Phone'
        OldValue=null:NULL
        NewValue=text:' 555 '
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:8
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'User'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'ClientSites'
        OldValue=text:'Test Hospital'
        NewValue=text:''
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'

        """;

    [Fact]
    public void Saving_a_new_and_an_existing_account_from_the_editor_stores_the_same_bytes()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var user = new User { Username = "wp62.client", FirstName = "Cli", LastName = " Ent ", OfficeNumber = "  ", AccessLevel = AccessLevels.Client };
        var id = UserManager.SaveAccount(user, "client-pass", [site.SiteID!.Value], null, pinChanged: false);
        user.FirstName = " Client ";
        user.PhoneNumber = " 555 ";
        UserManager.SaveAccount(user, null, [], null, pinChanged: false);

        StoredRows.Same(SavingANewStored, StoredRows.Dump("Users", $"ID = {id}", opaque: ["Password"]) + StoredRows.Audit("User", id));
        Assert.Equal(1, UserManager.GetUsers().Count(u => u.IsAdministrator));
        Assert.Empty(ClientAccess.GetSiteIds(id));
    }
}
