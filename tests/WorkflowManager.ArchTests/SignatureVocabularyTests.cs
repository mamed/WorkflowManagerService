using WorkflowManager.Client.Contracts.Signatures;
using WorkflowManager.Core.Signatures;

namespace WorkflowManager.ArchTests;

/// <summary>
/// The vocabulary of the records of the signatures, in the domain and in the contract of
/// the clients.
/// </summary>
/// <remarks>
/// The vocabulary is defined twice — once in the domain and once in the contract — and
/// the two catalogues have to hold the same values: a client stores the value of the
/// contract and the platform compares it with the value of the domain, so a value that
/// was added to one of them and not to the other is a value that a client cannot read.
/// </remarks>
public class SignatureVocabularyTests
{
    [Fact]
    public void The_catalogue_of_the_domain_and_the_catalogue_of_the_contract_agree()
    {
        string[] domain =
        {
            SignatureMethods.Pin,
            SignatureMethods.PkiX509,
            SignatureStatuses.Pending,
            SignatureStatuses.Valid,
            SignatureStatuses.Invalid,
            SignatureStatuses.Revoked,
        };

        string[] contract =
        {
            SignatureVocabularies.MethodPin,
            SignatureVocabularies.MethodPkiX509,
            SignatureVocabularies.StatusPending,
            SignatureVocabularies.StatusValid,
            SignatureVocabularies.StatusInvalid,
            SignatureVocabularies.StatusRevoked,
        };

        Assert.Equal(domain, contract);
    }
}
