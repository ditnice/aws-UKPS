namespace UKPS.Api.Application.Records.Errors;

/// <summary>
/// Represents an abstract base record for errors that can occur when retrieving the all records list.
/// </summary>
public abstract record GetAllRecordsError
{
    /// <summary>
    /// Represents an error indicating that the operation is not allowed, because the caller is not a horizon scanner.
    /// </summary>
    internal sealed record NotAllowed() : GetAllRecordsError;
}
