using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Records;

namespace Olympus_2.ViewModels.Messages;

/// <summary>
/// Team channels (MSG.07, staff only): the Team channels view lists the practice's channels about a site or a topic, and shows the
/// open channel's posts (record comments, so @mentions ring the bell) with a box to post. Client accounts never see them.
/// </summary>
public sealed partial class MessagesViewModel
{
    /// <summary>Shows the team channels instead of the conversations (staff).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsConversations))] private bool _showsChannels;

    /// <summary>The list and the open conversation are shown (neither the request board nor the team channels).</summary>
    public bool ShowsConversations => !ShowsBoard && !ShowsChannels;

    partial void OnShowsBoardChanged(bool value)
    {
        if (value) ShowsChannels = false;
        OnPropertyChanged(nameof(ShowsConversations));
        RefreshBoard();
    }

    partial void OnShowsChannelsChanged(bool value)
    {
        if (!value) return;
        ShowsBoard = false;
        LoadChannels();
    }

    [RelayCommand]
    private void ShowChannels()
    {
        if (IsStaff) ShowsChannels = true;
    }

    [ObservableProperty] private IReadOnlyList<TeamChannel> _channels = [];

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasChannel), nameof(ChannelTitle), nameof(ChannelSubline), nameof(CanPost), nameof(CloseChannelText))]
    private TeamChannel? _selectedChannel;

    public bool HasChannels => Channels.Count > 0;
    public bool HasChannel => SelectedChannel is not null;
    public string ChannelTitle => SelectedChannel is { } c ? "# " + c.Name : "";

    public string ChannelSubline => SelectedChannel is not { } c ? ""
        : string.Join(" · ", new[]
        {
            c.SiteId is { } site ? _sources?.SiteName(site) : "Topic", c.Purpose, c.CreatedByName is { } by ? "started by " + by : null,
            c.IsClosed ? "Closed" : null
        }.Where(p => !string.IsNullOrWhiteSpace(p)));

    public bool CanPost => SelectedChannel is { IsClosed: false };
    public string CloseChannelText => SelectedChannel?.IsClosed == true ? "Reopen" : "Close";

    [ObservableProperty] private IReadOnlyList<RecordComment> _channelPosts = [];

    public bool HasChannelPosts => ChannelPosts.Count > 0;

    partial void OnChannelPostsChanged(IReadOnlyList<RecordComment> value) => OnPropertyChanged(nameof(HasChannelPosts));

    partial void OnChannelsChanged(IReadOnlyList<TeamChannel> value) => OnPropertyChanged(nameof(HasChannels));

    partial void OnSelectedChannelChanged(TeamChannel? value)
    {
        ChannelDraft = string.Empty;
        LoadPosts();
    }

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(PostToChannelCommand))] private string _channelDraft = string.Empty;

    private void LoadChannels()
    {
        var keep = SelectedChannel?.Id;
        IReadOnlyList<TeamChannel> channels = [];
        if (Attempt(() => channels = TeamChannels.All()) is not null) return;
        Channels = channels;
        SelectedChannel = channels.FirstOrDefault(c => c.Id == keep) ?? channels.FirstOrDefault(c => !c.IsClosed);
        if (SelectedChannel?.Id == keep) LoadPosts();
    }

    private void LoadPosts()
    {
        IReadOnlyList<RecordComment> posts = [];
        if (SelectedChannel is { } channel) Attempt(() => posts = TeamChannels.Posts(channel.Id, GlobalConfig.currentUser?.UserId));
        ChannelPosts = posts;
    }

    private bool CanPostToChannel() => !string.IsNullOrWhiteSpace(ChannelDraft);

    [RelayCommand(CanExecute = nameof(CanPostToChannel))]
    private void PostToChannel()
    {
        if (SelectedChannel is not { } channel || GlobalConfig.currentUser is not { } me) return;
        var text = ChannelDraft;
        if (!Try("Post", () => TeamChannels.Post(channel.Id, text, me))) return;
        ChannelDraft = string.Empty;
        LoadPosts();
    }

    [RelayCommand]
    private void ToggleChannelClosed()
    {
        if (SelectedChannel is not { } channel || GlobalConfig.currentUser is not { } me) return;
        if (Try(channel.IsClosed ? "Reopen" : "Close", () => TeamChannels.SetClosed(channel.Id, !channel.IsClosed, me))) LoadChannels();
    }

    // ------------------------------------------------------------------ a new channel

    [ObservableProperty] private bool _isAddingChannel;
    [ObservableProperty] private string _newChannelName = string.Empty;
    [ObservableProperty] private string _newChannelPurpose = string.Empty;
    [ObservableProperty] private SiteOption? _newChannelSite;

    /// <summary>"No site (a topic)" and the sites.</summary>
    public IReadOnlyList<SiteOption> ChannelSiteOptions => [new SiteOption(null, "No site (a topic)"), ..NewSiteOptions];

    [RelayCommand]
    private void StartAddChannel()
    {
        NewChannelName = string.Empty;
        NewChannelPurpose = string.Empty;
        OnPropertyChanged(nameof(ChannelSiteOptions));
        NewChannelSite = ChannelSiteOptions[0];
        IsAddingChannel = true;
    }

    [RelayCommand]
    private void CancelAddChannel() => IsAddingChannel = false;

    [RelayCommand]
    private void AddChannel()
    {
        if (GlobalConfig.currentUser is not { } me) return;
        var id = 0;
        var name = NewChannelName.NullIfBlank() ?? NewChannelSite?.SiteId switch { null => "", _ => NewChannelSite.Name };
        if (!Try("New channel", () => id = TeamChannels.Add(name, NewChannelSite?.SiteId, NewChannelPurpose, me, _now()))) return;
        IsAddingChannel = false;
        LoadChannels();
        SelectedChannel = Channels.FirstOrDefault(c => c.Id == id) ?? SelectedChannel;
    }
}
