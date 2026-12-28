using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Signatures;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The records of the signatures (D18, D51): what a record carries and what the domain
/// refuses to write.
/// </summary>
public class SignatureRecordTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    private static readonly byte[] TheSignature = [0x30, 0x0d, 0x02, 0x01, 0x05];

    [Fact]
    public void A_record_carries_the_facts_about_the_signature_and_the_bytes_of_it()
    {
        var record = SignatureRecord.Create(
            "tenant-1",
            "document-1",
            SignatureMethod.PkiX509,
            SignatureStatus.Valid,
            "AB:CD",
            "a-token-of-a-time-stamp",
            "A1B2C3",
            CorrespondenceClassification.Normal,
            Now,
            "signer-1",
            TheSignature,
            Now);

        Assert.NotEqual(Guid.Empty, record.Id);
        Assert.Equal("tenant-1", record.TenantId);
        Assert.Equal("document-1", record.DocumentId);
        Assert.Equal(SignatureMethod.PkiX509, record.Method);
        Assert.Equal(SignatureStatus.Valid, record.Status);
        Assert.Equal("AB:CD", record.CertificateThumbprint);
        Assert.Equal("a-token-of-a-time-stamp", record.TimestampToken);
        Assert.Equal("a1b2c3", record.RenderedPdfSha256);
        Assert.Equal(CorrespondenceClassification.Normal, record.Classification);
        Assert.Equal(Now, record.SignedAtUtc);
        Assert.Equal("signer-1", record.SignerUserId);
        Assert.Equal(TheSignature, record.SignatureBytes);
    }

    [Fact]
    public void A_record_without_a_document_is_refused()
    {
        Assert.Throws<ArgumentException>(() => SignatureRecord.Create(
            "tenant-1",
            "  ",
            SignatureMethod.Pin,
            SignatureStatus.Valid,
            null,
            null,
            "A1B2C3",
            CorrespondenceClassification.Normal,
            Now,
            "signer-1",
            TheSignature,
            Now));
    }

    [Fact]
    public void A_record_without_the_hash_of_the_bytes_that_were_signed_is_refused()
    {
        // The hash is the evidence of what was signed (D18): a record without it says
        // nothing about what was signed.
        Assert.Throws<ArgumentException>(() => SignatureRecord.Create(
            "tenant-1",
            "document-1",
            SignatureMethod.Pin,
            SignatureStatus.Valid,
            null,
            null,
            "  ",
            CorrespondenceClassification.Normal,
            Now,
            "signer-1",
            TheSignature,
            Now));
    }

    [Fact]
    public void A_hash_that_is_not_a_hash_is_refused()
    {
        Assert.Throws<ArgumentException>(() => SignatureRecord.Create(
            "tenant-1",
            "document-1",
            SignatureMethod.Pin,
            SignatureStatus.Valid,
            null,
            null,
            "not-a-hash",
            CorrespondenceClassification.Normal,
            Now,
            "signer-1",
            TheSignature,
            Now));
    }

    [Fact]
    public void A_record_without_the_bytes_of_the_signature_is_refused()
    {
        Assert.Throws<ArgumentException>(() => SignatureRecord.Create(
            "tenant-1",
            "document-1",
            SignatureMethod.Pin,
            SignatureStatus.Valid,
            null,
            null,
            "A1B2C3",
            CorrespondenceClassification.Normal,
            Now,
            "signer-1",
            [],
            Now));
    }

    [Fact]
    public void A_signature_that_is_bigger_than_the_cap_of_the_house_is_refused()
    {
        var tooBig = new byte[SignaturePolicy.SignatureBytesMaxLength + 1];

        Assert.Throws<ArgumentException>(() => SignatureRecord.Create(
            "tenant-1",
            "document-1",
            SignatureMethod.Pin,
            SignatureStatus.Valid,
            null,
            null,
            "A1B2C3",
            CorrespondenceClassification.Normal,
            Now,
            "signer-1",
            tooBig,
            Now));
    }

    [Fact]
    public void A_method_that_is_not_one_of_the_two_is_refused()
    {
        Assert.Throws<ArgumentException>(() => SignatureRecord.Create(
            "tenant-1",
            "document-1",
            SignatureMethod.Unknown,
            SignatureStatus.Valid,
            null,
            null,
            "A1B2C3",
            CorrespondenceClassification.Normal,
            Now,
            "signer-1",
            TheSignature,
            Now));
    }

    [Fact]
    public void A_state_that_is_not_one_of_the_four_is_refused()
    {
        Assert.Throws<ArgumentException>(() => SignatureRecord.Create(
            "tenant-1",
            "document-1",
            SignatureMethod.Pin,
            SignatureStatus.Unknown,
            null,
            null,
            "A1B2C3",
            CorrespondenceClassification.Normal,
            Now,
            "signer-1",
            TheSignature,
            Now));
    }

    [Fact]
    public void The_methods_are_the_two_of_the_contract()
    {
        Assert.Equal("pin", SignatureMethod.Pin.ToWire());
        Assert.Equal("pki_x509", SignatureMethod.PkiX509.ToWire());

        Assert.True(SignatureMethods.TryParse("pin", out var pin));
        Assert.Equal(SignatureMethod.Pin, pin);

        Assert.True(SignatureMethods.TryParse("pki_x509", out var pki));
        Assert.Equal(SignatureMethod.PkiX509, pki);

        // A method that is not one of the two is not read as one of them: a record that
        // says how a document was signed and does not know is a record that lies.
        Assert.False(SignatureMethods.TryParse("a-method-of-nobody", out var unknown));
        Assert.Equal(SignatureMethod.Unknown, unknown);
    }

    [Fact]
    public void The_states_are_the_four_of_the_contract()
    {
        Assert.Equal("pending", SignatureStatus.Pending.ToWire());
        Assert.Equal("valid", SignatureStatus.Valid.ToWire());
        Assert.Equal("invalid", SignatureStatus.Invalid.ToWire());
        Assert.Equal("revoked", SignatureStatus.Revoked.ToWire());

        Assert.True(SignatureStatuses.TryParse("revoked", out var revoked));
        Assert.Equal(SignatureStatus.Revoked, revoked);

        Assert.False(SignatureStatuses.TryParse("a-state-of-nobody", out var unknown));
        Assert.Equal(SignatureStatus.Unknown, unknown);
    }

    [Fact]
    public void A_record_of_a_level_the_caller_may_not_see_is_not_visible_to_it()
    {
        Assert.True(SignaturePolicy.IsVisible(CorrespondenceClassification.Normal, cleared: false));
        Assert.False(SignaturePolicy.IsVisible(CorrespondenceClassification.Secret, cleared: false));
        Assert.False(SignaturePolicy.IsVisible(CorrespondenceClassification.Restricted, cleared: false));

        Assert.True(SignaturePolicy.IsVisible(CorrespondenceClassification.Restricted, cleared: true));
    }

    [Fact]
    public void The_levels_a_caller_sees_are_the_default_one_or_all_of_them()
    {
        Assert.Equal(
            [CorrespondenceClassification.Normal],
            SignaturePolicy.LevelsVisibleTo(cleared: false));

        Assert.Equal(
            SignaturePolicy.AllLevels,
            SignaturePolicy.LevelsVisibleTo(cleared: true));
    }
}
