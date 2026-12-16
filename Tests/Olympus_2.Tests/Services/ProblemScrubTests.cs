using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>What is cut out of log lines before they go into a problem report (Q23). Every name, number and key here is made up.</summary>
public sealed class ProblemScrubTests
{
    private static readonly string[] Names = ["Dana Lee", "dana.lee", "Siobhán O'Connor", "zt", "FRONT-DESK-7", "Service Desk"];

    [Theory]
    // folders and file names
    [InlineData(@"Could not find file 'C:\Users\dana.lee\Desktop\Jane Doe dose report.pdf'.", "dana", "Jane", "Doe")]
    [InlineData(@"Could not open C:\Users\Dana Lee\AppData\Roaming\Olympus\Olympus2\Logs\x.log", "Dana", "Lee", "AppData")]
    [InlineData(@"Access to the path \\hospital-nas\physics\Patients\Doe^Jane\CT1.dcm is denied.", "hospital-nas", "Doe", "Jane")]
    [InlineData("Could not read /Users/zack/Library/Application Support/Olympus/a.json", "zack", "Library")]
    [InlineData("Could not read \"/home/jdoe/scans/Jane Doe.dcm\" (twice)", "jdoe", "Jane")]
    [InlineData("The file 'Doe Jane 1950.xlsx' is open in another program", "Doe", "Jane", "1950")]
    // people
    [InlineData("Saved by dana.lee for Siobhán O'Connor", "dana", "Siobhán", "Connor")]
    [InlineData("LEE could not sign", "LEE")]
    [InlineData("Report to Dr. Marta Quigley failed", "Marta", "Quigley")]
    [InlineData("signed in as: mquigley, page Dashboard", "mquigley")]
    [InlineData("Patient: Jane Doe, CTDIvol 12.1", "Jane", "Doe")]
    [InlineData("MRN 00482913 was not matched", "00482913")]
    [InlineData("row 00482913 was not matched", "00482913")]
    [InlineData("PatientID=A-4829 DOB 1950-02-01", "1950-02-01")]
    // addresses
    [InlineData("Mail to jane.doe+ct@st-mary.example.org refused", "jane", "st-mary")]
    [InlineData("Call (555) 123-4567 or +44 20 7946 0958", "555", "7946")]
    [InlineData("Site at 1200 North Main Street, Springfield", "1200", "Main")]
    [InlineData("No connection could be made (10.20.30.41:8443)", "10.20.30.41")]
    [InlineData("No route to fe80:0:0:0:1c2d:aa:bb:1", "1c2d")]
    [InlineData("GET https://olympus.st-mary.example.org/sync/pull?user=dana&t=1 gave 500", "st-mary", "dana")]
    [InlineData("Computer: FRONT-DESK-7", "FRONT")]
    // secrets
    [InlineData("password=Sunny#Day9 was refused", "Sunny")]
    [InlineData("{\"refresh_token\": \"abc.DEF-123\", \"n\": 1}", "abc.DEF")]
    [InlineData("Authorization: Bearer q7Yt-99 xx", "q7Yt", "xx")]
    [InlineData("api-key: 'a b c'", "a b c")]
    [InlineData("client_secret = zzTop77", "zzTop77")]
    [InlineData("PIN 4821 refused", "4821")]
    [InlineData(@"Cannot open 'Data Source=C:\Users\dana.lee\x.db;Password=Sunny#Day9;Pooling=False'", "dana", "Sunny", "x.db")]
    [InlineData("Login failed: Server=db.st-mary.example.org;User Id=sa_dana;Pwd=hunter2", "st-mary", "sa_dana", "hunter2")]
    [InlineData("Cookie: session=abc; theme=dark", "abc", "dark")]
    [InlineData("key eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.sig-part", "eyJ")]
    [InlineData("hash 9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08", "9f86d0")]
    [InlineData("row 3f2504e0-4f89-11d3-9a0c-0305e82c3301 is gone", "3f2504e0")]
    [InlineData("Series 1.2.840.113619.2.55.3.604688.1 not found", "113619")]
    public void Personal_data_and_secrets_are_cut_out(string line, params string[] gone)
    {
        var clean = ProblemScrub.Clean(line, Names);
        Assert.Contains("[", clean);
        Assert.All(gone, text => Assert.DoesNotContain(text, clean, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Site_names_and_serial_numbers_are_cut_as_a_whole()
    {
        string[] phrases = ["St. Mary's Medical Center, North", "SN-48291-K", "2026"];
        var clean = ProblemScrub.Clean("2026-12-15 09:01:00.000 [ERROR] No room for st. mary's medical center, north unit SN-48291-K (SN-48291-KX stays)", [], phrases);
        Assert.Equal("2026-12-15 09:01:00.000 [ERROR] No room for [name] unit [name] (SN-48291-KX stays)", clean);
    }

    [Fact]
    public void Short_site_names_and_serial_numbers_go_as_whole_words_only()
    {
        var clean = ProblemScrub.Clean("Unit K7 at UW: 12 rows of UWS and K70 stay, a - too", [], ["UW", "K7", "a", "-", " "]);
        Assert.Equal("Unit [name] at [name]: 12 rows of UWS and K70 stay, a - too", clean);
    }

    [Fact]
    public void A_key_file_in_the_text_goes_whole()
    {
        var clean = ProblemScrub.Clean("before\n-----BEGIN PRIVATE KEY-----\nMIIEvQ\nabcd\n-----END PRIVATE KEY-----\nafter", Names);
        Assert.Equal("before\n[secret]\nafter", clean);
    }

    [Fact]
    public void What_a_developer_needs_stays()
    {
        const string entry = """
                             2026-12-15 09:14:02.118 [ERROR] Unhandled error on the UI thread
                             System.InvalidOperationException: The service desk list has 12 rows, not 13
                                at Olympus_2.ViewModels.UserListViewModel.LoadAsync(Int32 id) in C:\Users\dana.lee\src\Olympus\ViewModels\UserListViewModel.cs:line 214
                                at System.Threading.Tasks.Task.Execute()
                             SQLite Error 19: 'UNIQUE constraint failed: Units.SerialNumber'.
                             """;
        var clean = ProblemScrub.Clean(entry, Names);
        Assert.Contains("2026-12-15 09:14:02.118 [ERROR] Unhandled error on the UI thread", clean);
        Assert.Contains("System.InvalidOperationException: The service desk list has 12 rows, not 13", clean);
        Assert.Contains("at Olympus_2.ViewModels.UserListViewModel.LoadAsync(Int32 id) in UserListViewModel.cs:line 214", clean);
        Assert.Contains("SQLite Error 19: 'UNIQUE constraint failed: Units.SerialNumber'.", clean);
        Assert.DoesNotContain("dana", clean);
    }

    [Fact]
    public void A_name_in_a_username_with_a_number_goes_too()
    {
        var clean = ProblemScrub.Clean("dana_lee2 and DLee are not found, dana-lee@", Names);
        Assert.DoesNotContain("dana", clean);
        Assert.DoesNotContain("lee2", clean);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Nothing_gives_nothing(string? text) => Assert.Equal("", ProblemScrub.Clean(text, Names));
}
