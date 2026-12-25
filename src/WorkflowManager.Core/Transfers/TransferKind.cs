namespace WorkflowManager.Core.Transfers;

/// <summary>
/// The kind of a transfer of a correspondence: who the item goes to, and how.
/// </summary>
/// <remarks>
/// The kinds are the routing of M2-T1: the send, the send to the manager of the holder,
/// the send back to the officer the item came from, the advanced transfer to a named
/// officer, and the direct send.
/// </remarks>
public enum TransferKind
{
    /// <summary>The item goes to another officer.</summary>
    Send,

    /// <summary>The item goes to the manager of the officer who holds it.</summary>
    ToManager,

    /// <summary>The item goes back to the officer it came from.</summary>
    SendBack,

    /// <summary>The item goes to another officer, and the reason is written down.</summary>
    AdvancedTransfer,

    /// <summary>The item goes straight to its addressee, without a signature.</summary>
    DirectSend,
}

/// <summary>The names of the kinds of a transfer, as the contract of the CMS carries them.</summary>
public static class TransferKinds
{
    /// <summary>The name of the send.</summary>
    public const string Send = "send";

    /// <summary>The name of the send to the manager of the holder.</summary>
    public const string ToManager = "to_manager";

    /// <summary>The name of the send back.</summary>
    public const string SendBack = "send_back";

    /// <summary>The name of the advanced transfer.</summary>
    public const string AdvancedTransfer = "advanced_transfer";

    /// <summary>The name of the direct send.</summary>
    public const string DirectSend = "direct_send";

    /// <summary>The name of the kind, as the contract carries it.</summary>
    public static string ToWire(this TransferKind kind) =>
        kind switch
        {
            TransferKind.Send => Send,
            TransferKind.ToManager => ToManager,
            TransferKind.SendBack => SendBack,
            TransferKind.AdvancedTransfer => AdvancedTransfer,
            TransferKind.DirectSend => DirectSend,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind of a transfer is not known."),
        };

    /// <summary>
    /// Reads the kind of a transfer out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out TransferKind kind)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Send:
                kind = TransferKind.Send;
                return true;
            case ToManager:
                kind = TransferKind.ToManager;
                return true;
            case SendBack:
                kind = TransferKind.SendBack;
                return true;
            case AdvancedTransfer:
                kind = TransferKind.AdvancedTransfer;
                return true;
            case DirectSend:
                kind = TransferKind.DirectSend;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}
