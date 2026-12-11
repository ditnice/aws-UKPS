namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// A body that reviews organisation registrations. Each is an organisation whose enabled members
/// act for it while it is their selected organisation.
/// </summary>
public enum ApprovalBody
{
    /// <summary>National Institute for Health and Care Excellence.</summary>
    Nice = 0,

    /// <summary>Joint Committee on Vaccination and Immunisation.</summary>
    Jcvi = 1,

    /// <summary>Association of the British Pharmaceutical Industry.</summary>
    Abpi = 2,
}
