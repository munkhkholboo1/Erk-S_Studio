using ErkS.Studio;

namespace ErkS.Studio.App.Tests;

/// <summary>
/// 🔴 EC, 2026-12-07: the owner's handoff token was issued 11-30 08:27Z and Studio never
/// replaced it - a published token counted as «carried» however little of it was left - so on
/// the seventh day every plugin and the EC collaboration were refused with 401.
/// </summary>
public sealed class THEHandoffTokenISRenewedBEFOREItRunsOutTests
{
    private static readonly DateTimeOffset Issued = new(2026, 11, 30, 8, 27, 49, TimeSpan.Zero);

    private static StudioSsoIdentityInputs Inputs(DateTimeOffset now, string? token) => new(
        SignedInEmail: "owner@erk-s-design.mn",
        SeatBotId: null,
        SeatOrganizationId: null,
        SeatUnlocked: false,
        CanonicalFingerprint: "canonical",
        LegacyFingerprint: "legacy",
        HandoffToken: token,
        HandoffTokenExpiresAtUtc: token is null ? null : now + StudioSsoIdentityPublisher.Lifetime,
        HandoffTokenScope: StudioSsoHandoffScope.Person,
        NowUtc: now);

    private static StudioSsoIdentityRecord Published() =>
        StudioSsoIdentityPublisher.Build(Inputs(Issued, "token-1"), previous: null);

    [Fact]
    public void AFreshTokenIsKept()
    {
        Assert.True(StudioSsoHandoffRenewalPolicy.CarriesFreshToken(Published(), Issued.AddDays(2)));
    }

    [Fact]
    public void ONTheFifthDayTheTokenIsReplacedAndTheGenerationStays()
    {
        StudioSsoIdentityRecord stored = Published();
        DateTimeOffset fifthDay = Issued.AddDays(5);

        Assert.False(StudioSsoHandoffRenewalPolicy.CarriesFreshToken(stored, fifthDay));

        StudioSsoIdentityRecord renewed = StudioSsoIdentityPublisher.Build(
            Inputs(fifthDay, "token-2"),
            stored);
        Assert.Equal("token-2", renewed.HandoffToken);
        Assert.Equal(stored.Generation, renewed.Generation);
        Assert.Equal(fifthDay + StudioSsoIdentityPublisher.Lifetime, renewed.ExpiresAtUtc);
        Assert.True(StudioSsoIdentityPublisher.NeedsRewrite(renewed, stored, fifthDay));
    }

    [Fact]
    public void ARecordWithoutATokenIsNeverFresh()
    {
        StudioSsoIdentityRecord stored =
            StudioSsoIdentityPublisher.Build(Inputs(Issued, null), previous: null);
        Assert.False(StudioSsoHandoffRenewalPolicy.CarriesFreshToken(stored, Issued));
    }

    [Fact]
    public void THENextRenewalIsScheduledAtTheRenewalPoint()
    {
        StudioSsoIdentityRecord stored = Published();

        TimeSpan delay = StudioSsoHandoffRenewalPolicy.NextRenewalDelay(stored, Issued.AddDays(1));

        Assert.Equal(
            StudioSsoIdentityPublisher.Lifetime - StudioSsoIdentityPublisher.Lifetime / 3 - TimeSpan.FromDays(1),
            delay);
    }

    [Fact]
    public void ARenewalThatIsAlreadyDueRetriesLaterNotInALoop()
    {
        StudioSsoIdentityRecord stored = Published();

        TimeSpan delay = StudioSsoHandoffRenewalPolicy.NextRenewalDelay(stored, Issued.AddDays(6));

        Assert.Equal(StudioSsoHandoffRenewalPolicy.RetryAfterFailure, delay);
    }
}
