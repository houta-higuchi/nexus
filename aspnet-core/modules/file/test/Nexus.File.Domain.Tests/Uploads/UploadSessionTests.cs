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

    private static void AssertInvalid(Action action) =>
        Assert.Equal(UploadErrorCodes.InvalidUpload, Assert.Throws<BusinessException>(action).Code);
}
