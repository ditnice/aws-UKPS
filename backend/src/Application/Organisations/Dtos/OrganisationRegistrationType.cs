namespace UKPS.Api.Application.Organisations.Dtos;

/// <summary>
/// The type of organisation chosen when registering. Each maps to an organisation type and the
/// pharmaceutical entities it can record.
/// </summary>
public enum OrganisationRegistrationType
{
    /// <summary>
    /// An organisation developing treatment medicines.
    /// </summary>
    TreatmentMedicines = 0,

    /// <summary>
    /// An organisation developing preventative vaccines.
    /// </summary>
    PreventativeVaccines = 1,

    /// <summary>
    /// An organisation developing both treatment medicines and preventative vaccines.
    /// </summary>
    TreatmentMedicinesAndPreventativeVaccines = 2,

    /// <summary>
    /// A horizon scanning organisation.
    /// </summary>
    HorizonScanning = 3,

    /// <summary>
    /// A strategic reporting organisation.
    /// </summary>
    StrategicReporting = 4,
}
