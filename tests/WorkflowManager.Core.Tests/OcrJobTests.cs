using WorkflowManager.Core.Ocr;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The job of the OCR: the state machine of the job, the gate of the quality, and the
/// caps of the pages.
/// </summary>
public class OcrJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_job_opens_waiting()
    {
        var job = Job();

        Assert.Equal(OcrJobStatus.Queued, job.Status);
        Assert.Equal(0, job.PagesDone);
        Assert.Null(job.PagesTotal);
        Assert.Null(job.ErrorCode);
        Assert.False(job.QualityOk);
    }

    [Fact]
    public void A_job_moves_from_waiting_to_working()
    {
        var job = Job();

        job.StartProcessing(Now);

        Assert.Equal(OcrJobStatus.Processing, job.Status);
    }

    [Fact]
    public void A_job_that_is_working_cannot_start_its_work_again()
    {
        var job = Job();

        job.StartProcessing(Now);

        Assert.Throws<InvalidOperationException>(() => job.StartProcessing(Now));
    }

    [Fact]
    public void A_job_that_is_over_stays_over()
    {
        var job = Job();

        job.Complete(2, 2, true, Now);

        Assert.Equal(OcrJobStatus.Completed, job.Status);

        // Nothing leaves the two terminal states.
        Assert.Throws<InvalidOperationException>(() => job.Fail(OcrErrorCode.Timeout, Now));
        Assert.Throws<InvalidOperationException>(() => job.StartProcessing(Now));
        Assert.Throws<InvalidOperationException>(() => job.Complete(2, 2, true, Now));
    }

    [Fact]
    public void A_job_that_failed_carries_the_reason_of_its_failure()
    {
        var job = Job();

        job.Fail(OcrErrorCode.OcrClearanceDenied, Now);

        Assert.Equal(OcrJobStatus.Failed, job.Status);
        Assert.Equal(OcrErrorCode.OcrClearanceDenied, job.ErrorCode);
    }

    [Fact]
    public void An_attachment_has_at_most_fifty_pages()
    {
        var job = Job();

        Assert.Throws<InvalidOperationException>(() => job.Complete(51, 51, true, Now));
    }

    [Fact]
    public void The_gate_of_the_quality_is_seven_tenths()
    {
        Assert.False(OcrJob.MeetsQualityGate(0.69));
        Assert.True(OcrJob.MeetsQualityGate(0.70));
        Assert.True(OcrJob.MeetsQualityGate(0.91));
    }

    [Fact]
    public void A_job_that_is_stalled_is_one_of_five_minutes_old()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), OcrJob.StaleAfter);
    }

    /// <summary>The job of the test.</summary>
    private static OcrJob Job() =>
        OcrJob.Create(
            Guid.NewGuid(),
            "tenant-1",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Now);
}
