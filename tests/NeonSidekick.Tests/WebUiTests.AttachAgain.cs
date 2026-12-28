using System.Net;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// An upload sent again because its answer was lost (2026-12-28, the last-10 review's #44): the same id from the same page is the chip it made, even
/// with the row full; none once that chip was let go or sent; and nothing over a profile switch.
/// </summary>
public sealed partial class WebUiTests
{
    private const string UploadId = "upload-0123456789abcdef";

    private WebAttachReply Upload(string page, string? upload, long? epoch = null) =>
        _session.Attach(page, PdfBody(), epoch ?? _session.AttachEpoch, IPAddress.Loopback, upload);

    [Fact]
    public void AnUploadSentAgain_IsTheChipItMade_EvenWithTheRowFull()
    {
        string id = Upload(PageA, UploadId).Chip!.Id;
        for (int i = 1; i < WebUiSession.MaxHeldPerPage; i++)
        {
            Held(PageA);
        }

        var again = Upload(PageA, UploadId);

        Assert.Equal((200, id), (again.Status, again.Chip?.Id));
        Assert.Equal(WebUiSession.MaxHeldPerPage, _session.ChipsOf(PageA).Count);
        Assert.NotEqual(id, Upload(PageB, UploadId).Chip!.Id);   // another page's own
    }

    [Fact]
    public void AnUploadWithNoId_OrANewOne_IsAChipOfItsOwn()
    {
        Upload(PageA, null);
        Upload(PageA, null);
        Upload(PageA, UploadId);
        Assert.Equal(3, _session.ChipsOf(PageA).Count);
    }

    [Fact]
    public void AnUploadSentAgain_AfterItsChipWent_IsNotAttachedAnew()
    {
        string id = Upload(PageA, UploadId).Chip!.Id;
        _session.ForgetAttachment(new WebAttachForget { Page = PageA, Id = id }, null);

        var again = Upload(PageA, UploadId);

        Assert.Equal((200, null), (again.Status, again.Chip));
        Assert.Empty(_session.ChipsOf(PageA));
    }

    [Fact]
    public void AfterAProfileSwitch_AnUploadSentAgain_IsNew_AndOneBegunBeforeIt_IsRefused()
    {
        long before = _session.AttachEpoch;
        string id = Upload(PageA, UploadId).Chip!.Id;
        _session.ForgetAttachments();

        Assert.Equal(409, Upload(PageA, UploadId, before).Status);
        var again = Upload(PageA, UploadId);
        Assert.Equal(200, again.Status);
        Assert.NotEqual(id, again.Chip!.Id);
        Assert.Single(_session.ChipsOf(PageA));
    }
}
