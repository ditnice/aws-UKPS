namespace UKPS.Api.Application.InternalServices.Authorisation;

internal enum Operation
{
    Read = 0,

    /// <summary>
    /// Creating a record. Granted to standard and champion users for their own organisation. Not
    /// granted to super users.
    /// </summary>
    CreateRecord = 1,

    Update = 2,
    Delete = 3,
    SignUpUser = 4,

    /// <summary>
    /// Read access but only for champion/Super users, e.g. accessing
    /// another users' details.
    /// </summary>
    ElevatedRead = 5,

    /// <summary>
    /// Answering record content form pages on a draft revision. Granted to standard and champion
    /// users for their own organisation, unlike <see cref="Update"/>. Never granted to super users.
    /// </summary>
    EditRecordContent = 6,

    /// <summary>
    /// Putting a record on hold, resuming it or archiving it. Granted to standard and champion
    /// users for their own organisation. Not granted to super users.
    /// </summary>
    ChangeRecordStatus = 7,

    /// <summary>
    /// Discarding a record that has never been submitted. Granted to standard and champion users
    /// for their own organisation. Not granted to super users.
    /// </summary>
    DiscardRecord = 8,

    /// <summary>
    /// Confirming that a record's information or hold is current. Granted to standard and champion
    /// users for their own organisation. Not granted to super users.
    /// </summary>
    ConfirmRecord = 9,

    /// <summary>
    /// Viewing records from every organisation. Granted only to horizon scanners, who see records
    /// at a published, on hold or archived status. Not granted to anyone else.
    /// </summary>
    ViewAllRecords = 10,
}
