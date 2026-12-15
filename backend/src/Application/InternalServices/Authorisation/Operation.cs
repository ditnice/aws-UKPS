namespace UKPS.Api.Application.InternalServices.Authorisation;

internal enum Operation
{
    Read = 0,

    /// <summary>
    /// Creating a record. Granted to standard and champion users for their own organisation. Not
    /// granted to super users or to users in horizon scanning organisations.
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
    /// users for their own organisation, unlike <see cref="Update"/>. Never granted to super users
    /// or to users in horizon scanning organisations.
    /// </summary>
    EditRecordContent = 6,

    /// <summary>
    /// Putting a record on hold, resuming it or archiving it. Granted to standard and champion
    /// users for their own organisation. Not granted to super users or to users in horizon
    /// scanning organisations.
    /// </summary>
    ChangeRecordStatus = 7,

    /// <summary>
    /// Discarding a record that has never been submitted. Granted to standard and champion users
    /// for their own organisation. Not granted to super users or to users in horizon scanning
    /// organisations.
    /// </summary>
    DiscardRecord = 8,

    /// <summary>
    /// Confirming that a record's information or hold is current. Granted to standard and champion
    /// users for their own organisation. Not granted to super users or to users in horizon
    /// scanning organisations.
    /// </summary>
    ConfirmRecord = 9,

    /// <summary>
    /// Viewing records from every organisation. Granted only to users in horizon scanning
    /// organisations. Not granted to anyone else. This only authorises the access: the query that
    /// uses it decides which records are returned (e.g. by status).
    /// </summary>
    ViewAllRecords = 10,

    /// <summary>
    /// Adding records to and removing records from the user's own watchlist. Granted only to users
    /// in horizon scanning organisations. Not granted to anyone else.
    /// </summary>
    ManageWatchlist = 11,
}
