namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// Flags enum stored as integer. Organisation and TermsAcceptance can use Both;
/// UserOrgMembership uses Medicines or Vaccines only.
/// Represents the types of pharmaceutical entities.
/// </summary>
[Flags]
public enum PharmaceuticalEntity
{
    /// <summary>
    /// Represents medicines as a pharmaceutical entity.
    /// </summary>
    Medicines = 1,

    /// <summary>
    /// Represents vaccines as a pharmaceutical entity.
    /// </summary>
    Vaccines = 2,

    /// <summary>
    /// Represents both medicines and vaccines as pharmaceutical entities.
    /// </summary>
    Both = Medicines | Vaccines,
}
