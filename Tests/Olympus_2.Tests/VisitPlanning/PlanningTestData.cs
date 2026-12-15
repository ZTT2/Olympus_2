using System.Net;
using System.Net.Http;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;

namespace Olympus_2.Tests.VisitPlanning;

/// <summary>Accounts, tasks and a fake web service for the planning tests (QoL B2).</summary>
internal static class PlanningTestData
{
    public static User Admin => Account("ada", "Ada", "Min", AccessLevels.Administrator);

    /// <summary>The account with this login name, added first when there is none. Adding needs an administrator signed in.</summary>
    public static User Account(string login, string first, string last, int level = AccessLevels.Physicist)
    {
        var before = GlobalConfig.currentUser;
        try
        {
            GlobalConfig.currentUser = new User { UserId = 1, Username = "setup", AccessLevel = AccessLevels.Administrator };
            var id = Db.Query("SELECT ID FROM Users WHERE Username = $n", r => r.GetInt32(0), ("$n", login)).FirstOrDefault();
            if (id == 0) id = UserManager.AddUser(new User { Username = login, FirstName = first, LastName = last, AccessLevel = level, Role = "Physicist" }, "first-pass-1");
            return UserManager.GetUser(id)!;
        }
        finally
        {
            GlobalConfig.currentUser = before;
        }
    }

    public static CalendarTask Task(User person, DateTime start, DateTime end, string name = "Site visit", TaskKind kind = TaskKind.Visit, int? siteId = null,
        int? unitId = null, User? actor = null)
    {
        var task = new CalendarTask
        {
            Name = name, StartAt = start, EndAt = end, AssignedUserId = person.UserId!.Value, AssignedUserName = person.DisplayName, Kind = kind, SiteId = siteId, UnitId = unitId
        };
        task.Id = CalendarTaskRepository.SaveTask(task, [], [], actor ?? person);
        return task;
    }
}

/// <summary>Answers a request from a function and keeps the addresses asked for.</summary>
internal sealed class FakeWeb(Func<Uri, string?> answer) : HttpMessageHandler
{
    public List<Uri> Asked { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Asked.Add(request.RequestUri!);
        return answer(request.RequestUri!) is { } text
            ? System.Threading.Tasks.Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) })
            : throw new HttpRequestException("offline");
    }
}
