using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.InternalServices.Communication;

/// <summary>
/// The entity an email is about, e.g. the record that was approved.
/// </summary>
/// <param name="Type">The kind of entity.</param>
/// <param name="Id">The entity's primary key.</param>
public sealed record EmailRelatedEntity(EmailRelatedEntityType Type, int Id);
