using Nexus.File.Errors;
using Nexus.File.Uploads;
using Volo.Abp;
using Xunit;

namespace Nexus.File.Domain.Tests.Uploads;

public sealed class UploadSessionTests
{
    public UploadSessionTests()
    {
    }

    [Fact]
    public void Merge_lease_rejects_a_live_competitor_and_fences_the_old_owner()
    {
        var session = UploadSession.Multipart(Guid.NewGuid(), Guid.NewGuid(), "test", 0, "{}", null);
        var now = DateTime.UtcNow;
        session.BeginMerge([], now, new UploadRetention());
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        session.ClaimMerge(first, now);
        Assert.Throws<BusinessException>(() => session.ClaimMerge(second, now.AddSeconds(1)));
        now = now.AddMinutes(15);
        Assert.False(session.ReleaseMerge(first, now));
        session.ClaimMerge(second, now);
        Assert.False(session.ReleaseMerge(first, now));
        Assert.True(session.ReleaseMerge(second, now));
    }

    [Fact]
    public void Ordinary_upload_accepts_ten_GiB_and_rejects_one_extra_byte()
    {
        static UploadSession Ordinary(long bytes) =>
            new UploadSession(Guid.NewGuid(), Guid.NewGuid(), "test", "application/octet-stream", bytes, "{}");

        Assert.Equal(10_737_418_240, Ordinary(10_737_418_240).FileSize);
        AssertInvalid(() => Ordinary(10_737_418_241));
    }

    [Fact]
    public void Multipart_upload_respects_one_based_part_numbers_and_exact_final_length()
    {
        static UploadSession Multipart(long bytes) =>
            UploadSession.Multipart(Guid.NewGuid(), Guid.NewGuid(), "test", bytes, "{}", null);

        var full = Multipart(10_737_418_240);
        Assert.Equal(8_388_608, full.PartSize);
        Assert.Equal(1280, full.PartCount);
        for (var part = 1; part <= 1280; part++)
            Assert.Equal(8_388_608, full.ExpectedSize(part));
        AssertInvalid(() => full.ExpectedSize(0));
        AssertInvalid(() => full.ExpectedSize(1281));
        AssertInvalid(() => Multipart(10_737_418_241));
        Assert.Equal(3, Multipart(8_388_611).ExpectedSize(2));
        Assert.Equal(0, Multipart(0).PartCount);
    }

    [Fact]
    public void Idle_expiry_preserves_a_terminal_status_for_thirty_days_from_the_deadline()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var policy = new UploadRetention();
        var session = UploadSession.Multipart(Guid.NewGuid(), Guid.NewGuid(), "a", 3, "{}", null);
        session.Refresh(start, policy);
        Assert.Equal("Uploading", session.StatusAt(start.AddHours(23), policy));
        Assert.Equal("Expired", session.StatusAt(start.AddDays(1), policy));
        Assert.Equal("Expired", session.StatusAt(start.AddDays(30), policy));
        Assert.Equal(UploadErrorCodes.UploadMissing,
            Assert.Throws<BusinessException>(() => session.StatusAt(start.AddDays(31), policy)).Code);
        Assert.Equal(UploadErrorCodes.UploadConflict,
            Assert.Throws<BusinessException>(() => session.Refresh(start.AddDays(2), policy)).Code);
    }

    [Fact]
    public void Cancelled_request_cannot_be_reactivated_or_extended_by_late_requests()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var policy = new UploadRetention { IdleHours = 4, TerminalDays = 2 };
        var session = UploadSession.Multipart(Guid.NewGuid(), Guid.NewGuid(), "a", 3, "{}", null);
        session.Refresh(start, policy);
        Assert.Equal("Expired", session.StatusAt(start.AddHours(4), policy));
        session.Cancel(start, policy);
        session.Cancel(start.AddDays(1), policy);
        Assert.Equal("Cancelled", session.StatusAt(start.AddDays(1), policy));
        Assert.Equal(UploadErrorCodes.UploadConflict,
            Assert.Throws<BusinessException>(() => session.Refresh(start.AddDays(1), policy)).Code);
        Assert.Equal(UploadErrorCodes.UploadMissing,
            Assert.Throws<BusinessException>(() => session.StatusAt(start.AddDays(2), policy)).Code);
    }

    [Fact]
    public void Completed_request_outlives_the_seven_day_session_until_day_thirty()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var policy = new UploadRetention();
        var session = UploadSession.Multipart(Guid.NewGuid(), Guid.NewGuid(), "a", 0, "{}", null);
        var request = new UploadRequest(session.Id, "key", "{}");
        session.BeginMerge([], start, policy);
        session.FinishMerge("digest");
        session.Complete(Guid.NewGuid());
        session.SaveResult("result", start, policy);
        request.RecordResult(session, start, policy);
        Assert.Equal("Completed", session.StatusAt(start.AddDays(6), policy));
        Assert.Equal(UploadErrorCodes.UploadMissing,
            Assert.Throws<BusinessException>(() => session.StatusAt(start.AddDays(7), policy)).Code);
        Assert.Equal("result", request.ResultAt(start.AddDays(8)));
        Assert.Equal("result", request.ResultAt(start.AddDays(29)));
        Assert.Null(request.ResultAt(start.AddDays(30)));
    }

    private static void AssertInvalid(Action action) =>
        Assert.Equal(UploadErrorCodes.InvalidUpload, Assert.Throws<BusinessException>(action).Code);
}
