using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ErkS.Studio;

/// <summary>«Хамтын ажил»: invitations waiting for an answer, and the cloud projects worked on with others.</summary>
internal sealed partial class ShellView
{
    private readonly StackPanel sharedInvitations = new();
    private readonly UniformGrid sharedProjectGrid = new() { Columns = 4, Margin = new Thickness(-8, 0, -8, 0) };
    private readonly TextBlock sharedProjectsEmpty = HomeHint();
    private bool answeringInvitation;

    private UIElement BuildSharedWorkPage()
    {
        var page = new StackPanel { Margin = new Thickness(40, 34, 40, 34) };
        page.Children.Add(new TextBlock { Text = "Хамтын ажил", FontSize = 24, FontWeight = FontWeights.Bold, Foreground = StudioTheme.TextBrush });
        page.Children.Add(new TextBlock
        {
            Text = "Бусадтай хамт ажилладаг үүлэн төслүүд, танд ирсэн урилга",
            FontSize = 13,
            Foreground = StudioTheme.MutedTextBrush,
            Margin = new Thickness(0, 6, 0, 24),
        });
        page.Children.Add(SharedHeading("Урилга"));
        page.Children.Add(sharedInvitations);
        page.Children.Add(SharedHeading("Хамтын төслүүд"));
        page.Children.Add(sharedProjectsEmpty);
        page.Children.Add(sharedProjectGrid);
        page.SizeChanged += (_, args) => sharedProjectGrid.Columns = Math.Clamp((int)(args.NewSize.Width / HomeCardMinWidth), 1, 6);
        RefreshSharedWorkPage();
        return new ScrollViewer
        {
            Content = page,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
    }

    private static TextBlock SharedHeading(string text) => new()
    {
        Text = text,
        FontSize = 17,
        FontWeight = FontWeights.Bold,
        Foreground = StudioTheme.TextBrush,
        Margin = new Thickness(0, 4, 0, 12),
    };

    private void RefreshSharedWorkPage()
    {
        sharedInvitations.Children.Clear();
        List<StudioProjectMembershipInvitation> waiting = WaitingInvitations();
        foreach (StudioProjectMembershipInvitation invitation in waiting)
        {
            sharedInvitations.Children.Add(new Border
            {
                Background = StudioTheme.PanelBrush,
                BorderBrush = StudioTheme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(18, 14, 18, 16),
                Margin = new Thickness(0, 0, 0, 12),
                MaxWidth = 420,
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = BuildInvitationRow(invitation),
            });
        }
        if (waiting.Count == 0)
            sharedInvitations.Children.Add(new TextBlock { Text = "Хариу хүлээж буй урилга алга.", FontSize = 12.5, Foreground = StudioTheme.FaintTextBrush, Margin = new Thickness(0, 0, 0, 22) });

        sharedProjectGrid.Children.Clear();
        foreach (ProjectRow row in projectRows
                     .Where(row => row.StorageState.Storage == ProjectStorage.CloudShared)
                     .OrderByDescending(row => row.UpdatedAtUtc))
        {
            sharedProjectGrid.Children.Add(BuildHomeProjectCard(row));
        }
        sharedProjectsEmpty.Text = account.IsSignedIn
            ? "Хамтын төсөл алга. Үүлэн төслийн «Оролцогчид» хуудаснаас хүн урина."
            : "Бүртгэлээрээ нэвтэрмэгц хамтын төслүүд энд харагдана.";
        sharedProjectsEmpty.Visibility = sharedProjectGrid.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private List<StudioProjectMembershipInvitation> WaitingInvitations() => notificationInvitations.Received
        .Where(item => item.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase))
        .OrderBy(item => item.InvitedAtUtc)
        .ToList();

    private UIElement BuildInvitationRow(StudioProjectMembershipInvitation invitation)
    {
        var stack = new StackPanel { MinWidth = 264 };
        stack.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(invitation.ProjectName) ? invitation.ProjectCode : invitation.ProjectName,
            ToolTip = invitation.ProjectCode,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        // The invitation carries role codes only; just the one that cannot change anything is sure by its name.
        string roles = invitation.Roles.Length == 0
            ? ""
            : invitation.Roles.All(role => role.Equals("ProjectViewer", StringComparison.OrdinalIgnoreCase)) ? "Үзэх эрхтэй" : "Ажиллах эрхтэй";
        stack.Children.Add(new TextBlock
        {
            Text = (roles.Length > 0 ? roles + " · " : "") + invitation.InvitedByEmail,
            ToolTip = $"{invitation.InvitedByEmail} урьсан ({string.Join(", ", invitation.Roles)}). {invitation.ExpiresAtUtc.ToLocalTime():yyyy-MM-dd} хүртэл хүчинтэй",
            FontSize = 12,
            Foreground = StudioTheme.FaintTextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 4, 0, 11),
        });
        var buttons = new UniformGrid { Rows = 1, Margin = new Thickness(-5, 0, -5, 0) };
        Button accept = StudioWidgets.CreatePrimaryButton("Хүлээн авах");
        accept.Margin = new Thickness(5, 0, 5, 0);
        accept.Click += async (_, _) => await AnswerInvitationAsync(invitation, accept: true);
        Button decline = StudioWidgets.CreateButton("Татгалзах");
        decline.Margin = new Thickness(5, 0, 5, 0);
        decline.Click += async (_, _) => await AnswerInvitationAsync(invitation, accept: false);
        accept.IsEnabled = decline.IsEnabled = !answeringInvitation;
        buttons.Children.Add(accept);
        buttons.Children.Add(decline);
        stack.Children.Add(buttons);
        return stack;
    }

    /// <summary>The same answer «Мэдэгдэл» gives: joining is confirmed first, declining is not.</summary>
    private async Task AnswerInvitationAsync(StudioProjectMembershipInvitation invitation, bool accept)
    {
        if (answeringInvitation)
            return;
        if (accept && !StudioRelationshipBoundary.Confirm(
                Window.GetWindow(Root),
                StudioRelationshipAction.AcceptProjectMembership,
                invitation.InvitedByEmail))
        {
            return;
        }
        StudioOperationContext operationContext = CaptureOperationContext();
        answeringInvitation = true;
        RefreshHomeInvitation();
        try
        {
            if (accept)
                await account.AcceptMembershipInvitationAsync(invitation.InvitationId);
            else
                await account.DeclineMembershipInvitationAsync(invitation.InvitationId);
            if (!IsOperationContextCurrent(operationContext))
                return;
            notificationInvitations.Received.RemoveAll(item =>
                item.InvitationId.Equals(invitation.InvitationId, StringComparison.OrdinalIgnoreCase));
            SetStatus(accept ? $"{invitation.ProjectCode} төсөлд нэгдлээ." : "Урилгаас татгалзлаа.");
        }
        catch (Exception exception) when (exception is StudioAccountException or HttpRequestException or TaskCanceledException)
        {
            SetStatus("Урилгын хариуг илгээж чадсангүй: " + exception.Message);
        }
        finally
        {
            answeringInvitation = false;
            UpdateNotificationsButton();
        }
        if (accept && IsOperationContextCurrent(operationContext))
            await RefreshProjectsAsync();
    }
}
