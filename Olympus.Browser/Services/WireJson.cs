using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.Services;

public sealed record LoginBody(string Username, string Password, string DeviceName, bool DatabaseEncrypted);

/// <summary>The answer of <c>/auth/login</c> and <c>/auth/refresh</c>.</summary>
public sealed record TokenAnswer(string AccessToken, string RefreshToken);

public sealed record RefreshBody(string RefreshToken);

public sealed record NewPasswordBody(string Username, string CurrentPassword, string NewPassword);

public sealed record ErrorAnswer(string? Error);

/// <summary>Source-generated JSON: a trimmed browser build has no reflection-based serializer.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(LoginBody))]
[JsonSerializable(typeof(TokenAnswer))]
[JsonSerializable(typeof(RefreshBody))]
[JsonSerializable(typeof(NewPasswordBody))]
[JsonSerializable(typeof(ErrorAnswer))]
[JsonSerializable(typeof(ClientDashboardResponse))]
[JsonSerializable(typeof(ClientUnitsResponse))]
[JsonSerializable(typeof(ClientUnitDetail))]
[JsonSerializable(typeof(ClientRoomResponse))]
[JsonSerializable(typeof(ClientConversationsResponse))]
[JsonSerializable(typeof(ClientConversationDetail))]
[JsonSerializable(typeof(ClientSendMessage))]
[JsonSerializable(typeof(ClientMarkRead))]
[JsonSerializable(typeof(ClientWriteAnswer))]
public sealed partial class WireJson : JsonSerializerContext;
