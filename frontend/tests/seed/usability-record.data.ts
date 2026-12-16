/**
 * The Phase B usability-testing record, from the "Inputted information" column of
 * "UKPS- Phase B Mock Record for Usability Testing (Sheet1).csv", mapped to the form's labels.
 *
 * Questions the sheet marks "LEAVE BLANK" are not here. The clinical trials section is left
 * "Not yet started", as the test scenario needs. Service readiness and archive/hold are left alone.
 *
 * The UK submission date (September 2029) is after the UK licence date (January to March 2029) on
 * purpose: the clash is part of the test scenario. Rules between dates on different pages never
 * stop a page saving, so the error only shows on check your answers.
 */

export type Quarter =
  'January to March' | 'April to June' | 'July to September' | 'October to December'

export type PrecisionDate =
  | { precision: 'Estimated quarter'; quarter: Quarter; year: number }
  | { precision: 'Estimated month'; month: number; year: number }

/** A hierarchical choice, by the codes its options start with, such as `10` for "10: …". */
export type CodedChoice = { code: string; childCode?: string }

export const usabilityRecord = {
  create: {
    companyCode: 'PHARM-0905AB',
    genericName: 'Drazamine',
    title:
      'Drazamine for JPsA - 2nd line, SC- adolescents treatment resistant to methotrexate alone',
  },
  indicationDetails: {
    indication: 'juvenile psoriatic arthritis; treatment resistance to methotrexate alone',
    // 10: Musculoskeletal and joint diseases > 10.1: Drugs used in rheumatic diseases and gout
    bnfChapter: { code: '10', childCode: '10.1' } satisfies CodedChoice,
    // 5: Dermatology, then 19: Rheumatology > 19.2: Juvenile idiopathic arthritis
    therapeuticAreas: [{ code: '5' }, { code: '19', childCode: '19.2' }] satisfies CodedChoice[],
    paediatric: 'This product is exclusively for children',
    cancer: 'No',
    rareDisease: 'No',
    formulation: 'Subcutaneous injection',
    presentation:
      'Patients who are not responsive to methotrexate as first line treatment, TNF is the mediating factor and biologic treatment is recommended for stabalising inflammatory aspect of condition',
    modeOfAction:
      'Tamp-down on inflammation, neutralising TNF-alpha reducing downstream inflammatory signals. This eases swelling, tissue damage, and pain in patients. PEGylation effects and reduced placental transfer',
    doseRegimen:
      'Patient takes 300mg every 2 weeks for 3 doses, then maintenance 150mg every 2 weeks once clinical response is confirmed',
    personalisedMedicine: 'No',
    technologyStatus: 'New chemical/biological entity',
  },
  developmentBackground: {
    repurposed: 'No',
    originalDeveloper: 'Yes',
    coMarketed: 'No',
  },
  mhra: {
    procedure: 'International Recognition Procedure',
    ukSubmissionDate: {
      precision: 'Estimated month',
      month: 9,
      year: 2029,
    } satisfies PrecisionDate,
    ukLicenceDate: {
      precision: 'Estimated quarter',
      quarter: 'January to March',
      year: 2029,
    } satisfies PrecisionDate,
    ukConditionalApproval: 'Yes',
    referenceRegulator: 'European Union',
    route: 'Route A',
    internationalSubmissionDate: {
      precision: 'Estimated quarter',
      quarter: 'April to June',
      year: 2028,
    } satisfies PrecisionDate,
    internationalLicenceDate: {
      precision: 'Estimated quarter',
      quarter: 'October to December',
      year: 2028,
    } satisfies PrecisionDate,
    internationalConditionalApproval: 'Yes',
  },
  htaAndLaunch: {
    submitForHta: 'Yes',
    htaBodies: ['NICE'],
    htaDetails: 'N/A - initial route is NICE only',
    niceAlignedPathway: 'Yes',
    ukLaunchDate: {
      precision: 'Estimated quarter',
      quarter: 'July to September',
      year: 2029,
    } satisfies PrecisionDate,
  },
  specialDesignation: {
    orphanStatus: 'No submission intended',
    // Not in the sheet, but required for the task to be completed. The ATMP question has no
    // "No submission intended" option, so "No" is the closest.
    atmpClassification: 'No',
    pimDesignation: 'No submission intended',
  },
} as const
