namespace WorkflowManager.Core.Ocr;

/// <summary>
/// The reason a job of the OCR failed.
/// </summary>
/// <remarks>
/// The reasons are the ones of the specification of the CMS:
/// <list type="bullet">
/// <item><description><see cref="Timeout"/> — the work took longer than its cap.</description></item>
/// <item><description><see cref="TooLarge"/> — the object has too many pages or is too heavy.</description></item>
/// <item><description><see cref="UnreadableLanguage"/> — no page yielded readable text.</description></item>
/// <item><description><see cref="OcrUnavailable"/> — the sweeper found the job stalled.</description></item>
/// <item><description><see cref="OcrClearanceDenied"/> — the classification of the object did not permit the OCR.</description></item>
/// </list>
/// The names of the reasons are the ones of the contract, in capitals.
/// </remarks>
public enum OcrErrorCode
{
    /// <summary>The work took longer than the cap of the service.</summary>
    Timeout = 0,

    /// <summary>The object has more pages or more bytes than the cap of the service.</summary>
    TooLarge = 1,

    /// <summary>No page of the object yielded detectable Arabic or English text.</summary>
    UnreadableLanguage = 2,

    /// <summary>The service of the OCR was not there, or the job stalled for five minutes.</summary>
    OcrUnavailable = 3,

    /// <summary>The classification of the object did not permit the OCR.</summary>
    OcrClearanceDenied = 4,
}

/// <summary>The names of the reasons of a failure of the OCR, as the contract of the CMS carries them.</summary>
public static class OcrErrorCodes
{
    /// <summary>The name of the reason of a job that took too long.</summary>
    public const string Timeout = "TIMEOUT";

    /// <summary>The name of the reason of a job whose object was too large.</summary>
    public const string TooLarge = "TOO_LARGE";

    /// <summary>The name of the reason of a job whose text was not readable.</summary>
    public const string UnreadableLanguage = "UNREADABLE_LANGUAGE";

    /// <summary>The name of the reason of a job whose service was not there.</summary>
    public const string OcrUnavailable = "OCR_UNAVAILABLE";

    /// <summary>The name of the reason of a job whose object was not cleared for the OCR.</summary>
    public const string OcrClearanceDenied = "OCR_CLEARANCE_DENIED";

    /// <summary>The name of the reason, as the contract carries it.</summary>
    public static string ToWire(this OcrErrorCode code) =>
        code switch
        {
            OcrErrorCode.Timeout => Timeout,
            OcrErrorCode.TooLarge => TooLarge,
            OcrErrorCode.UnreadableLanguage => UnreadableLanguage,
            OcrErrorCode.OcrUnavailable => OcrUnavailable,
            OcrErrorCode.OcrClearanceDenied => OcrClearanceDenied,
            _ => throw new ArgumentOutOfRangeException(
                nameof(code),
                code,
                "The reason of a failure of the OCR is not known."),
        };

    /// <summary>
    /// Reads the reason of a failure out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out OcrErrorCode code)
    {
        switch (value?.Trim())
        {
            case Timeout:
                code = OcrErrorCode.Timeout;
                return true;
            case TooLarge:
                code = OcrErrorCode.TooLarge;
                return true;
            case UnreadableLanguage:
                code = OcrErrorCode.UnreadableLanguage;
                return true;
            case OcrUnavailable:
                code = OcrErrorCode.OcrUnavailable;
                return true;
            case OcrClearanceDenied:
                code = OcrErrorCode.OcrClearanceDenied;
                return true;
            default:
                code = default;
                return false;
        }
    }
}
