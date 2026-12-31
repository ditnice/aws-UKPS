using System.Globalization;

namespace UKPS.Api.Application.InternalServices.Outbox;

/// <summary>
/// The entity a message is about. Messages for the same entity are handled in order, and one that
/// fails holds back the rest. Rows outlive deployments, so the format must not change.
/// </summary>
internal readonly record struct OutboxEntityKey
{
    private readonly string _value;

    private OutboxEntityKey(string kind, int id) =>
        _value = string.Create(CultureInfo.InvariantCulture, $"{kind}:{id}");

    public static OutboxEntityKey ForUser(int id) => new("user", id);

    public static OutboxEntityKey ForRecord(int id) => new("record", id);

    public static OutboxEntityKey ForUserRegistration(int id) => new("user-registration", id);

    public static OutboxEntityKey ForOrganisationRegistration(int id) =>
        new("organisation-registration", id);

    public override string ToString() => _value;
}
