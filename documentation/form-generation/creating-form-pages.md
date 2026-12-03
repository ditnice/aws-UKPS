# Creating form pages

> **Status: implemented** for the first delivery (Medicine form, Indication details). See
> [ADR-006](../ADR/ADR-006-attribute-annotated-record-content-forms.md).

This guide explains how to put questions on a record content form by annotating EF entities. The
worked example is the Indication details section of the Medicine form. The designs are in
[`screenshots/`](screenshots/):

- [indication](screenshots/screen-one.png);
- BNF chapter: [chapter](screenshots/screen-two-part-1.png),
  [chapter list](screenshots/screen-two-part-2.png),
  [subchapter](screenshots/screen-two-part-3.png),
  [subchapter list](screenshots/screen-two-part-4.png);
- therapeutic area: [area list](screenshots/screen-three-part-1.png),
  [disease or condition](screenshots/screen-three-part-2.png),
  [chosen pair](screenshots/screen-three-part-3.png);
- [treating children](screenshots/screen-four.png);
- [treating cancer](screenshots/screen-five.png).

For how the pieces fit together, read the [high-level design](high-level-design.md) first.

If a page only uses existing controls, rules and option providers, adding it is a **backend-only
change** made entirely in the entity file. The frontend renders whatever the form model
describes. You only touch the frontend to add a new control.

## Before you start

| What                                                                         | Where                                                                                                              |
| ---------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------ |
| Attributes                                                                   | `backend/src/Persistence/FormAnnotations/`                                                                         |
| Content entities                                                             | `backend/src/Persistence/Entities/MedicinesRevisionContent/`, `VaccinesRevisionContent/`, `SharedRevisionContent/` |
| Option keys (provider names, for registration and `[FormOptions]` overrides) | `backend/src/Persistence/FormAnnotations/OptionKeys.cs`                                                            |
| Option providers                                                             | `backend/src/Application/RecordForms/Options/` (`MedicineOptionProviders.cs`)                                      |
| Form versions                                                                | `backend/src/Application/RecordForms/FormVersions.cs`                                                              |
| Tests                                                                        | `backend/tests/Application/RecordForms/`                                                                           |
| Question components                                                          | `frontend/src/components/DynamicForm/questions/`                                                                   |

## Attribute reference

| Attribute                                           | On       | Arguments                                                                                                                                                              | Notes                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                         |
| --------------------------------------------------- | -------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `FormLayout` subclass                               | class    | `RecordType`, sections, tasks, pages                                                                                                                                   | One per record type, such as `MedicineFormLayout`. Declares every section, task and page once: ID, title and order, and a page's `CommercialInConfidence` flag. Each page ID is a `const string` on the layout. See [Step 2](#step-2-add-the-page-to-the-layout-and-choose-the-row-source)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| `[FormEntity]`                                      | class    | `RowSource`                                                                                                                                                            | Marks a content entity whose properties hold questions. All of its pages must be in one form                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |
| `[FormPage(id)]`                                    | property |                                                                                                                                                                        | `id` is a page ID from the layout (the layout's constant). The page decides the question's task, section and form, and holds its title, order and `CommercialInConfidence` flag                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| `[FormField(id, label, control)]`                   | property | `Hint`, `Display`, `Width`, `Order`, `Placeholder`, `ChildLabel`, `ChildPlaceholder`, `AddAnotherLabel`, `CheckAnswersAddLabel`, `ItemLabel`, `RemoveLabel`, `ItemKey` | `Order` only matters on pages with several questions. `Placeholder` is for `Select` and `HierarchicalSelect`; the `Child…` properties for `HierarchicalSelect` (`ChildLabel` is required); `AddAnotherLabel` for a multi-value `HierarchicalSelect`, a `Group` or a `TextList`; `CheckAnswersAddLabel` (the add button on check your answers), `ItemLabel` (required) and `ItemKey` for a `Group`; `RemoveLabel` for a `Group`, `TextList` or multi-value `HierarchicalSelect`, which also takes an `ItemLabel`; `Width` (a `FormInputWidth`) overrides the default two-thirds width of a `Text` input (a character count such as `Chars20` or a share of the container such as `Full`) or of each entry of a `TextList` (a share of the container only). See [Groups and text lists](#groups-and-text-lists) |
| `[FormRequired(message)]`                           | property |                                                                                                                                                                        |                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| `[FormMaxLength(max, message)]`                     | property |                                                                                                                                                                        | `Text`, `Textarea`, `TextList`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                |
| `[FormMaxItems(max, message)]`                      | property |                                                                                                                                                                        | `Checkbox`, multi-value `HierarchicalSelect`, `TextList`, `Group`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                             |
| `[FormDistinct(message)]`                           | property |                                                                                                                                                                        | No repeated values, ignoring case: the entries of a `TextList`, or a group question's answer across the group's items. The error is shown against each repeat                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                 |
| `[FormOptions(key)]`                                | property |                                                                                                                                                                        | Chooses a provider other than the default for the property's type. Only needed when several providers offer the same type                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| `[FormIgnore(reason)]`                              | property |                                                                                                                                                                        | Not a question. The reason is required                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| `[FormValuePrefixes(prefixes...)]`                  | property | `Digits`, `Name`                                                                                                                                                       | Required on `PrefixedNumber`, not allowed on any other control. The fixed prefixes offered before the digits, in order. `Digits` sets an exact number of digits; `Name` is what the error messages call the number (default `ID`). See [Prefixed numbers](#prefixed-numbers)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |
| `[FormDateEvent(dateEvent)]`                        | property |                                                                                                                                                                        | Required on `PrecisionDate`, `ActualMonth` and `ActualDate`: the `DateEventType` the regulatory date row is stored with. A `PrecisionDate` or `ActualDate` also needs `Name`, the date in its error messages. See [Dates](#dates)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                             |
| `[FormShowWhen(questionId, values...)]`             | property |                                                                                                                                                                        | The question applies only when an earlier question on the same page has one of the values. See [Conditional questions and pages](#conditional-questions-and-pages)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |
| `[FormPageShowWhen(pageId, questionId, values...)]` | class    |                                                                                                                                                                        | The page applies only when a question on an earlier page has one of the values. One per page                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |
| `[FormListSource<TEnum>(navigation, kind)]`         | property |                                                                                                                                                                        | On an unmapped property: a `TextList` of the rows of a collection shared with other lists, told apart by an enum column. See [Text lists](#text-lists)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |

`FormControl`: `Text`, `Textarea`, `Radio`, `Select`, `Checkbox`, `HierarchicalSelect`,
`PrecisionDate`, `ActualMonth`, `ActualDate`, `PrefixedNumber`, `Group`, `TextList`.
`FormRowSource`: `FirstSave` (default), `RecordCreation`.

The form hierarchy is **section → task → page → question**. Sections, tasks and pages are
declared once per record type, in the form's layout (`MedicineFormLayout`). Put `[FormPage]` on
each question property, naming its page with the layout's constant; the layout decides the page's
task and section. Page order is local to its task, and question order is local to its page. A
task may contain many pages, and a page may contain questions from multiple entities.

```csharp
internal sealed class MedicineFormLayout()
    : FormLayout(
        RecordType.Medicine,
        [
            new FormLayoutSection(
                "indication-and-development",
                "Provide indication and development information",
                10,
                [
                    new FormLayoutTask(
                        "indication-details",
                        "Indication details",
                        10,
                        [
                            new FormLayoutPage(Indication, "Indication", 10),
                            new FormLayoutPage(BnfChapter, "BNF chapter", 20),
                            // ...
                        ]
                    ),
                    // ...
                ]
            ),
            // ...
        ]
    )
{
    /// <summary>The "Indication" page's ID.</summary>
    public const string Indication = "indication";

    /// <summary>The "BNF chapter" page's ID.</summary>
    public const string BnfChapter = "bnf-chapter";

    // ...
}
```

## Worked example: the Indication details section

This is the whole of `MedicinesIndicationDetail` as it would be annotated for the first
delivery. Every mapped scalar property has either `[FormField]` or `[FormIgnore]`; that is the
[coverage rule](#step-1-account-for-every-property). Each question names its page with a
`MedicineFormLayout` constant; the page's title and order, and its task and section, come from the
layout.

```csharp
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Persistence.FormAnnotations;

namespace UKPS.Api.Persistence.Entities.MedicinesRevisionContent;

[FormEntity]
internal sealed class MedicinesIndicationDetail
{
    [FormIgnore("Database identity")]
    public int Id { get; set; }

    [FormIgnore("Revision ownership is supplied by the server")]
    public int RevisionId { get; set; }

    [FormPage(MedicineFormLayout.Indication)]
    [FormField(
        "medicines_indication_detail.indication",
        "What is the indication this product is seeking a licence for?",
        FormControl.Textarea,
        Hint = "Describe the indication as you intend to apply for licensing in the UK. ...\n\nYou can edit these details at any time throughout product development.")]
    [FormRequired("Enter the indication this product is seeking a licence for")]
    [FormMaxLength(2000, "Indication must be 2000 characters or fewer")]
    public string? Indication { get; set; }

    // The most specific BNF entry chosen: a subchapter, or the chapter if none is picked.
    [FormPage(MedicineFormLayout.BnfChapter)]
    [FormField(
        "medicines_indication_detail.bnf_chapter_id",
        "Select the BNF chapter for this product",
        FormControl.HierarchicalSelect,
        Placeholder = "Choose BNF chapter",
        ChildLabel = "Select the BNF subchapter (optional)",
        ChildPlaceholder = "Choose BNF subchapter")]
    [FormRequired("Choose a BNF chapter")]
    public int? BnfChapterId { get; set; }

    [FormPage(MedicineFormLayout.Paediatric)]
    [FormField(
        "medicines_indication_detail.indication_is_paediatric",
        "Is this product intended to treat children?",
        FormControl.Radio)]
    [FormRequired("Select whether this product is intended to treat children")]
    public IndicationPaediatricStatus? IndicationIsPaediatric { get; set; }

    [FormPage(MedicineFormLayout.Cancer)]
    [FormField(
        "medicines_indication_detail.indication_is_cancer",
        "Is this a product intended to treat cancer?",
        FormControl.Radio)]
    [FormRequired("Select whether this product is intended to treat cancer")]
    public YesNoUnknown? IndicationIsCancer { get; set; }

    [FormPage(MedicineFormLayout.RareDisease)]
    [FormField(
        "medicines_indication_detail.indication_is_rare_disease",
        "Is this a product intended to treat a rare disease?",
        FormControl.Radio,
        Hint = "A disease is considered rare if fewer than 5 in 10,000 people have it. Select yes if this medicine is intended to treat a rare disease, even if you have not applied for orphan status.")]
    [FormRequired("Select whether this product treats a rare disease")]
    public YesNoUnknown? IndicationIsRareDisease { get; set; }

    [FormIgnore("No page designed yet")]
    public int? FormulationTypeId { get; set; }

    [FormIgnore("No page designed yet")]
    public string? Presentation { get; set; }

    [FormIgnore("No page designed yet")]
    public string? ModeOfAction { get; set; }

    [FormIgnore("No page designed yet")]
    public string? ProposedDoseRegimen { get; set; }

    [FormIgnore("No page designed yet")]
    public YesNoUnknown? IsPersonalisedMedicine { get; set; }

    [FormIgnore("No page designed yet")]
    public MedicineTechnologyStatus? MedicineTechnologyStatus { get; set; }

    // Navigation: no annotation needed unless it backs a question.
    public RecordWorkflow.RecordRevision? Revision { get; set; }
    public ReferenceData.BnfChapter? BnfChapter { get; set; }
    public ReferenceData.FormulationType? FormulationType { get; set; }

    // Junction navigation backing a multi-select question.
    [FormPage(MedicineFormLayout.TherapeuticArea)]
    [FormField(
        "medicines_indication_detail_therapeutic_area",
        "Select the most appropriate therapeutic area(s) for this product (optional)",
        FormControl.HierarchicalSelect,
        Display = "combobox",
        Hint = "You can select up to 3 therapeutic areas if this product is cross-cutting. If this product genuinely spans more than 3 therapeutic areas, select the 3 most clinically relevant. If you are unsure, you can move on and answer this question later.",
        Placeholder = "Choose a therapeutic area",
        ChildLabel = "Select the disease or condition (optional)",
        ChildPlaceholder = "Choose a disease or condition",
        AddAnotherLabel = "Add another therapy area",
        ItemLabel = "Therapeutic area",
        RemoveLabel = "Remove therapeutic area")]
    [FormMaxItems(3, "Select up to 3 therapeutic areas")]
    public ICollection<MedicinesIndicationDetailTherapeuticArea> TherapeuticAreas { get; set; } = [];
}
```

The scanner turns this into one task, containing the following pages in order:

| Order | Page ID            | Question ID                                              | Control                         | Binding              |
| ----- | ------------------ | -------------------------------------------------------- | ------------------------------- | -------------------- |
| 10    | `indication`       | `medicines_indication_detail.indication`                 | `Textarea` (explicit)           | Column, string       |
| 20    | `bnf-chapter`      | `medicines_indication_detail.bnf_chapter_id`             | `HierarchicalSelect` (explicit) | Column, reference ID |
| 30    | `therapeutic-area` | `medicines_indication_detail_therapeutic_area`           | `HierarchicalSelect` (explicit) | Junction             |
| 40    | `paediatric`       | `medicines_indication_detail.indication_is_paediatric`   | `Radio`                         | Column, enum         |
| 50    | `cancer`           | `medicines_indication_detail.indication_is_cancer`       | `Radio`                         | Column, enum         |
| 60    | `rare-disease`     | `medicines_indication_detail.indication_is_rare_disease` | `Radio`                         | Column, enum         |

Declaration order in the file does not matter; only the page's `Order` in the layout does. For
example, the therapeutic area question is declared last but its page sorts third.

## Step 1: Account for every property

In a `[FormEntity]` entity, every mapped scalar property needs `[FormField]` or `[FormIgnore]`.
If you add a column to a content entity, the API will not start until you have made that
choice. Use `[FormIgnore]` with a reason that a reviewer can understand:

- `"Database identity"`, `"Revision ownership is supplied by the server"`: never on a form.
- `"No page designed yet"`: intended for a form, but not designed. Search for this reason to
  find work still to do.
- `"Conditional reveal not supported yet"`: intended for a form, but it only makes sense revealed
  under another answer that forms cannot test yet, such as a reference data option ("Other") on
  data with no `Code`. See [Rules for conditions](#rules-for-conditions).
- `"Set by record creation"`: collected elsewhere, for example by the create record form.

Navigation properties are exempt, unless they back a junction question.

## Step 2: Add the page to the layout, and choose the row source

Find the task in the form's layout (`MedicineFormLayout`). If it is not there, add it to its
section, or add the section. Add the page to the task, with a `const string` for the page ID:

```csharp
new FormLayoutSection(
    "indication-and-development",
    "Provide indication and development information",
    10,
    [
        new FormLayoutTask(
            "indication-details",
            "Indication details",
            10,
            [
                new FormLayoutPage(Indication, "Indication", 10),
                new FormLayoutPage(BnfChapter, "BNF chapter", 20),
            ]
        ),
    ]
),
```

- **Section, task and page IDs**: lowercase slugs. A section ID is unique in its form; task and
  page IDs are unique across every form. Sections are ordered by their order within the form,
  tasks by theirs within the section, and pages by theirs within the task.
- **Section title**: the dataset's section name, such as "Provide indication and development
  information". It is the heading above the section's tasks in the task list. Each task's title
  is the dataset's sub-section name, and is also the caption above every page in the task.
- **Section sub text** and **task hint** (optional): pass `SubText: "..."` to a
  `FormLayoutSection` to show text under its heading in the task list, and `Hint: "..."` to a
  `FormLayoutTask` to show a hint under its link. Both are plain text: a blank line starts a new
  paragraph and lines starting `- ` make a list. They must not be blank when set, and they are
  part of the form fingerprint, so changing one needs a version bump.
- **Page title** and **`CommercialInConfidence`**: see [step 4](#step-4-add-the-page-and-the-field).
  Pass `CommercialInConfidence: true` to show the "Commercial in confidence" badge above the
  heading.
- **Pages without questions**: a page with no questions yet, and a task or section with no such
  pages, are left out of the form, so you can add a page before its questions. A task must
  declare at least one page.

Then put `[FormEntity]` on the entity if it isn't already there:

```csharp
[FormEntity]
```

- **One form per entity**: an entity's pages must all be in tasks of one form. A content entity
  shared between record types cannot yet be on both forms.
- **`RowSource`** says how the revision's row for this entity comes to exist:
  - **`FirstSave`** (the default): the first save that writes to the entity creates the row.
    This is only allowed if the entity has no non-nullable columns besides `Id` and
    `RevisionId`. `MedicinesIndicationDetail` qualifies.
  - **`RecordCreation`**: record creation inserts the row, and the form only updates it. Use
    this for entities with required columns, such as `RecordProductDetail`, whose company code
    and record title the record cannot be created without:

    ```csharp
    [FormEntity(RowSource = FormRowSource.RecordCreation)]
    internal sealed class RecordProductDetail { ... }
    ```

The entity must have an `int RevisionId` foreign key to `RecordRevision`. That is how the form
finds the revision's row.

## Step 3: Choose the IDs

**Page ID**: a lowercase slug used in the URL, for example `bnf-chapter`. It must match
`^[a-z0-9]+(-[a-z0-9]+)*$` and be unique across every form. It is declared in the layout (step 2).
If you name an existing page, your question joins that page (see [Pages that span
entities](#pages-that-span-entities)).

**Question ID**: snake_case `entity.property`, for example
`medicines_indication_detail.bnf_chapter_id`.

- Use the singular entity name, not the database table name.
- For a junction, use the junction entity name alone, for example
  `medicines_indication_detail_therapeutic_area`.
- The ID must match `^[a-z0-9_]+(\.[a-z0-9_]+)?$` and be unique across the whole form.

The question ID is used as:

- the payload key;
- the validation error key;
- the frontend field name;
- the audit `field_path`.

It is written out by hand, so renaming a C# property does not change it. **Never change an ID
once it has been released.**

## Step 4: Add the page and the field

```csharp
[FormPage(MedicineFormLayout.BnfChapter)]
[FormField(
    "medicines_indication_detail.bnf_chapter_id",
    "Select the BNF chapter for this product",
    FormControl.Select)]
```

- **Page title** (in the layout): a short name for the page.
- **Single-question page**: the question's label becomes the `<h1>`, and the task title is shown
  as the caption above it. A page whose other questions are all revealed beneath options of one
  question (see [Conditional questions and pages](#conditional-questions-and-pages)) counts as a
  single-question page.
- **Page with several questions**: the page title is the `<h1>`, each question shows its own
  label, and `FormField.Order` sets their order.
- **Gaps in `Order`**: leave gaps (10, 20, 30) so that pages can be inserted later without
  renumbering.

### Choose a control

Every `[FormField]` names its control as the third argument. It must be one of the allowed
controls for the property type:

| Property type                                                | Allowed                                      | Answer on the wire                     | Frontend component                                                          |
| ------------------------------------------------------------ | -------------------------------------------- | -------------------------------------- | --------------------------------------------------------------------------- |
| `string`                                                     | `Text`, `Textarea`, `PrefixedNumber`         | `string \| null`                       | `Input` / `Textarea` / `Select` plus `Input`                                |
| non-flags enum                                               | `Radio`, `Select`                            | `string \| null` (member name)         | NDS radios / `Select`                                                       |
| `int?` reference FK                                          | `Radio`, `Select`, `HierarchicalSelect`      | `string \| null` (ID)                  | NDS radios / `Select` / parent and child `Select`s                          |
| `[Flags]` enum                                               | `Checkbox`                                   | `string[]` (member names)              | NDS checkboxes                                                              |
| junction navigation                                          | `Checkbox`, `HierarchicalSelect`             | `string[]` (IDs)                       | NDS checkboxes / repeated parent and child `Select`s                        |
| `int?` FK to `RegulatoryDate`                                | `PrecisionDate`, `ActualMonth`, `ActualDate` | `string \| null` (see [Dates](#dates)) | Precision radios revealing the parts / month and year / day, month and year |
| collection navigation to child rows with their own questions | `Group`                                      | array of objects keyed by child ID     | Stacked add another (`AddAnotherGroup`)                                     |
| collection navigation to child rows with one string column   | `TextList`                                   | `string[]`, in order                   | Inline add another (`AddAnother`)                                           |

`HierarchicalSelect` is for reference data with a `ParentId`: the user picks a parent, then
optionally a child, and the answer is the most specific choice. It needs a tree provider (see
step 5). On a junction it repeats in the stacked add another layout (as a `Group` does): each entry is headed
by its `ItemLabel` and number, with a remove button once there are several and an **Add another**
button up to the `MaxItems` rule. A single blank entry counts as unanswered; once
there are several, the page flags each blank entry instead of silently dropping it. See
[Hierarchical selects](high-level-design.md#hierarchical-selects).

`Display = "combobox"` asks the frontend for a searchable combobox. Until that is built, it is
ignored and the control renders as plain dropdowns or checkboxes.

### Prefixed numbers

`PrefixedNumber` is a dropdown of fixed prefixes beside a text box for the digits, for one
`string` column. Name the prefixes with `[FormValuePrefixes]` and, optionally, the empty dropdown
text with `Placeholder`. For example (the NICE technology appraisal ID):

```csharp
[FormField(
    "record_hta.nice_ta_development_id",
    "Enter the NICE technology appraisal development ID for this product (optional)",
    FormControl.PrefixedNumber,
    Placeholder = "Choose ID type")]
[FormValuePrefixes("GID-TA", "GID-HST")]
public string? NiceTaDevelopmentId { get; set; }
```

- **Stored and sent** as one string, the prefix followed by the digits, for example
  `GID-TA10234`. No migration is needed for an existing text column.
- **One prefix:** with a single prefix there is nothing to choose, so it is shown as a fixed
  prefix box on the input instead of a dropdown, as for the ClinicalTrials.gov `NCT` number.
- **Exact digits:** `[FormValuePrefixes("NCT", Digits = 8)]` needs exactly 8 digits ("ID must
  be 8 digits long"); without `Digits`, up to 5 are allowed ("ID must not be longer than 5
  digits").
- **Name:** the messages call the number "ID" unless `Name` says otherwise, so
  `[FormValuePrefixes("NCT", Digits = 8, Name = "Trial number")]` gives "Trial number must be 8
  digits long". It starts a sentence, so capitalise it. It must not be blank.
- **Rules:** blank is fine. A prefix with no digits is saved as blank. Digits with no known
  prefix give "Select ID type". Anything other than `0` to `9` after the prefix gives "ID must
  be a whole positive number". A prefix may not end in a digit or start another prefix.
- `PrefixedNumberAnswer` (backend) and `lib/dynamic-form/prefixedNumber.ts` (frontend) hold the
  rules; `prefixed-number-cases.json` keeps them in step.
- The prefixes reach the page as `prefixes` on the question.

### Groups and text lists

A **group** repeats several questions per item, in the MoJ add another stacked layout: each item is
headed "Clinical trial 1", "Clinical trial 2" and so on, with a remove button once there are
several, and an add another button below. A **text list** repeats one text box, in the inline
layout. A group's question may itself be a text list (one level of nesting); a group inside a group
is not supported. The worked example is the Clinical trials task:

```csharp
// On RecordClinicalTrialInformation, the content row the group hangs off.
[FormPage(MedicineFormLayout.ClinicalTrialDetails)]
[FormField(
    "record_clinical_trial",
    "Enter clinical trial details",
    FormControl.Group,
    ItemLabel = "Clinical trial",
    AddAnotherLabel = "Add another clinical trial",
    CheckAnswersAddLabel = "Add clinical trial",
    RemoveLabel = "Remove clinical trial")]
[FormRequired("Add at least one clinical trial")]
public ICollection<RecordClinicalTrial> ClinicalTrials { get; set; } = [];

// On RecordClinicalTrial, the child entity: no [FormEntity] or [FormPage].
[FormField("clinical_trials_gov_number", "Trial number from clinical trials.gov",
    FormControl.PrefixedNumber, Order = 20)]
[FormValuePrefixes("NCT", Digits = 8)]
[FormRequired("Enter the trial number from ClinicalTrials.gov")]
public required string ClinicalTrialsGovNumber { get; set; }

[FormField("other_registry_numbers", "Trial number from other registry (optional)",
    FormControl.TextList, AddAnotherLabel = "Add another trial number", Order = 30)]
[FormDistinct("Trial number from other registry must be different for each entry")]
public ICollection<OtherClinicalTrialNumber> OtherClinicalTrialNumbers { get; set; } = [];
```

- **Where it hangs.** The group is a collection navigation on a `[FormEntity]` entity's row. The
  child entity is scanned through it: every mapped column needs `[FormField]` or `[FormIgnore]`,
  and its questions take the group's page. Clinical trials share their revision's
  `RecordClinicalTrialInformation` row through an alternate key on `RevisionId`.
- **Child questions** may be `Text`, `Textarea`, `PrefixedNumber` or `TextList`, with
  `[FormRequired]`, `[FormMaxLength]` and `[FormDistinct]`. Their IDs are local to the group
  (`study_name`, no dotted prefix). They cannot be conditions or have conditions.
- **A text list's child entity** has exactly one string column (the entry) and optionally an
  `int? DisplayOrder`, which is written from 1 in order.
- **On the wire** a group is `[{"study_name": "...", "clinical_trials_gov_number": "...",
"other_registry_numbers": ["..."]}]`; a text list is an ordered `string[]`. Blank text list
  entries are dropped, except that the page flags each blank entry of a required text list once
  there are several, with the question's `Required` message, so a stray blank box is not silently
  lost.
- **Errors** are keyed by 0-based position: `record_clinical_trial[0].study_name`, and for a text
  list entry `record_clinical_trial[0].other_registry_numbers[1]`. The page maps them back onto the
  item, numbering text list entries as shown (the server numbers them without blanks).
- **Saving** matches items to stored rows. With `ItemKey`, an item keeps the row holding the same
  key answer (ignoring case), so removing one trial leaves the others on their own rows; items
  still unmatched (new, or with an edited key) reuse a leftover row between their neighbours, so
  the stored order holds. Without `ItemKey`, items are matched by position; clinical trials have
  none, because NCT numbers can repeat. Rows left over (and their own child rows) are deleted, and
  missing ones are added.
- **Audit:** one row for the whole group. With `ItemKey`, it is a JSON object keyed by that
  question's answer, so items can be matched however they move, for example
  `{"NCT06123456":{"other_registry_numbers":["ISRCTN12345678"],"study_name":"ION-UK"}}`. The item
  key must be a required, distinct question of the group. Without it, as for clinical trials, the
  items are listed in order.
- **Focus** follows the MoJ pattern: adding an item focuses its first field; removing one focuses
  a heading (the list's legend, or the previous item's heading).

When several lists share one collection, told apart by an enum column, put each list on an
unmapped property with `[FormListSource<TEnum>]` naming the navigation and the list's enum
member; the type argument makes the compiler check that the kind is a member of that enum. The
list then reads, writes and counts only the rows of its kind, and gives new rows that kind. The
names and identifiers page does this for the generic names and other identifiers, both stored in
`RecordProductDetail.NamesAndIdentifiers`:

```csharp
[FormPage(MedicineFormLayout.NamesAndIdentifiers)]
[FormField(CreationPageFieldPaths.GenericNames, "Active substance", FormControl.TextList,
    AddAnotherLabel = "Add another active substance", ItemLabel = "Generic name", Order = 40)]
[FormRequired("Enter generic name")]
[FormDistinct("Generic names must be distinct")]
[FormListSource<NameAndIdentifierType>(nameof(NamesAndIdentifiers), NameAndIdentifierType.GenericName)]
public IEnumerable<string> GenericNames => Names(NameAndIdentifierType.GenericName);
```

The property's own value is not used by the form, but a getter that returns the entries keeps
it useful elsewhere. It must not be mapped by EF, which a getter-only property is not.

### Hints

- Pass hint text with `Hint = "..."`. A blank line (`\n\n`) starts a new paragraph.
- A `Checkbox` or `Radio` question hint can contain links, written `[link text](https://...)`. They open
  in a new tab, and "(opens in a new tab)" is added to the link text. Only `https` URLs without spaces
  or brackets become links. Hints on other controls and on options are plain text.
- Hints are shown above the input and linked to it with `aria-describedby`.
- A radio option can carry its own hint. Register the enum with the three-part overload of `AddEnum`, `(Value, Label, Hint)`; see the `BiomarkerType` provider in `MedicineOptionProviders`. The hint shows under that option, and it is part of the form fingerprint, so changing it needs a version bump.
- On a single-question page, the label is visually hidden on the field because it is already
  the page heading. Screen readers still announce it.

### Dates

A date is stored as a `RegulatoryDate` row that the entity's `int?` foreign key points to. Put
the question on the foreign key column (not the navigation), and name the event with
`[FormDateEvent]`. A `PrecisionDate` also gives the date a `Name` for its error messages. For
example:

```csharp
[FormField(
    "record_mhra_date.uk_licence_date",
    "What is the UK regulatory licence date?",
    FormControl.PrecisionDate)]
[FormDateEvent(DateEventType.UkLicence, Name = "licence")]
[FormRequired("Select an option")]
public int? UkLicenceDateId { get; set; }
```

- **`PrecisionDate`** asks for the type of date first (estimated quarter, estimated month or
  actual date) and reveals the parts it needs. With none chosen, the `[FormRequired]` message is
  shown on the radios. Once one is chosen, the error is shown above its parts and names the date,
  checked in this order:
  - a part is blank: "Enter the actual licence date", marking the blank parts;
  - a part is not real (month 16, year 20AB, 31 April): "Actual date of licence must be a real
    date", marking those parts;
  - the date is on the wrong side of today: "Actual date of licence must be today or in the
    past" or "Estimated date of licence must be in the future", marking every part.
- **`ActualMonth`** asks for the month and year of an event that has happened, such as the
  global first submission. It is stored with `date_precision` `ActualMonth`, and cannot
  trigger a condition.
- **`ActualDate`** asks for the day, month and year of an event that has happened, such as the
  date an EU orphan status was granted, with no choice of precision. It is stored with
  `date_precision` `ActualDate`, must be today or earlier, and cannot trigger a condition. Its
  `Name` is in its error, for example "Actual date of EU orphan medicine status must be today or
  in the past".
- **Stored** as a real date with its precision: Q2 2027 is `date_value` `2027-04-01` with
  `date_precision` `EstimatedQuarter`, so dates can be compared and reported on whatever their
  precision. `is_confidential` is set for estimated dates and cleared for actual dates and
  months.
- **Audited** as the row's contents in JSON, for example
  `{"date_precision":"EstimatedQuarter","date_value":"2027-04-01","is_confidential":true}`.
- **On the wire** between the page and the API, the answer is one string: `yyyy-Qn`, `yyyy-MM`
  or `yyyy-MM-dd` for a `PrecisionDate`, `yyyy-MM` for an `ActualMonth` and `yyyy-MM-dd` for an
  `ActualDate`. `DateAnswer` and the frontend's `lib/dynamic-form/dates.ts` both parse it;
  `date-cases.json` keeps them in step. A date that is not real (31 April, month 13, quarter 5)
  is rejected with "Actual date of licence must be a real date" (taken as actual when it has a
  day, otherwise estimated), or "Enter a real date" for an `ActualMonth` or `ActualDate`. The
  page checks each part first, as above; the server checks the whole answer, and its errors mark
  every part.
- **Checked against today in UTC**, on both the server (`DateAnswer.Today`) and the page
  (`utcToday`), so the two always agree: an actual date must be today or earlier, an actual
  month this month or earlier, and an estimate must be for a quarter or month that has not
  ended, so the current quarter or month is allowed. During British Summer Time, between 00:00
  and 01:00 UK time, today is still the previous day.
- **Never converted between time zones.** A date answer is a calendar date with no time of day,
  so it is stored as a `DateOnly`, sent as ISO `yyyy-MM-dd` (or the month and quarter forms
  above) and shown as entered; display code formats it in UTC (see `recordValueFormatters.ts`).
  Only timestamps, such as audit times, are UTC instants converted to local time in the UI.
- The question ID drops the `_id` suffix, because the answer is a date, not an ID.
- The entity needs a navigation to `RegulatoryDate` for the foreign key; the form loads the date
  through it. The row is created by the first answer, updated in place, and deleted when the
  answer is cleared. A stored date is read at a precision the control offers: an `ActualMonth` reads any date
  as its month, an `ActualDate` reads any date as an actual date on its first day, and a
  `PrecisionDate` reads an actual month as an actual date on its first day.
  The row keeps its precision until the answer is changed.

## Step 5: Add options

Choice controls (`Radio`, `Select`, `Checkbox`, `HierarchicalSelect`) take their options from a
provider registered in C#. Attributes cannot hold queries, so the list itself lives in code.

You don't usually name the provider. A question uses the one provider registered for its type:

- an enum property uses the enum provider of that enum;
- a reference ID or junction uses the reference provider of the referenced entity, or the
  reference tree provider for a `HierarchicalSelect`.

Add `[FormOptions(key)]` only when several providers offer the same type, for example a second
label set for `YesNoUnknown`. Startup fails if a question has no matching provider, or several
and no `[FormOptions]`.

### Using an existing provider

| Key (`OptionKeys`)                       | Kind                              | Offers                                                                                                    |
| ---------------------------------------- | --------------------------------- | --------------------------------------------------------------------------------------------------------- |
| `yes-no-unknown` (`YesNoUnknown`)        | Enum `YesNoUnknown`               | Yes, No, Unknown at this stage. Two providers offer `YesNoUnknown`, so name this one with `[FormOptions]` |
| `yes-no` (`YesNo`)                       | Enum `YesNo`                      | Yes, No                                                                                                   |
| `clinical-trials-recruiting-in-uk`       | Enum `YesNoUnknown`               | Yes, trials are open and recruiting in the UK; No; Unknown at this stage                                  |
| `paediatric-status` (`PaediatricStatus`) | Enum `IndicationPaediatricStatus` | Exclusively for children, Both children and adults, Exclusively for adults, Unknown at this stage         |
| `bnf-chapters` (`BnfChapters`)           | Reference tree `BnfChapter`       | Chapters with their sections, labelled `"1: Gastro-Intestinal System"` and `"1.3: Antisecretory drugs…"`  |
| `therapeutic-areas` (`TherapeuticAreas`) | Reference tree `TherapeuticArea`  | Areas with their diseases or conditions, labelled `"1: Addiction"` and `"1.3: Smoking cessation"`         |

### Adding a provider

Add its key to `OptionKeys` in `Persistence/FormAnnotations/` (it is only a string, so entities can
use it in `[FormOptions]` without depending on Application). Then register the provider in
`MedicineOptionProviders.cs`, or a vaccine equivalent:

```csharp
// Enum: values in display order, with labels.
registry.AddEnum(OptionKeys.YesNoUnknown,
    (YesNoUnknown.Yes, "Yes"),
    (YesNoUnknown.No, "No"),
    (YesNoUnknown.Unknown, "Unknown at this stage"));

// Flat reference data (for Radio, Select, Checkbox): a query (filter and order) and a
// projection. Both must translate to SQL. The last argument is the parent ID, null here.
registry.AddReference<FormulationType>(OptionKeys.FormulationTypes,
    q => q.OrderBy(x => x.Label),
    x => new ReferenceOptionRow(x.Id, x.Label, x.IsArchived, null));

// Two-level reference data (for HierarchicalSelect). ParentId links children to parents; the
// query's order is kept within each level. More than two levels throws.
registry.AddReferenceTree<BnfChapter>(OptionKeys.BnfChapters,
    q => q.OrderBy(x => x.DisplayOrder).ThenBy(x => x.Id),
    x => new ReferenceOptionRow(x.Id, x.Code + ": " + x.Label, x.IsArchived, x.ParentId));
```

`FormulationTypes` is registered in `MedicineOptionProviders`; the example above illustrates
ordering by label rather than the registered provider's ID order.

The query and projection are described for the form fingerprint by `ExpressionDescription`, so
they must not capture variables: use literals in the lambdas. Startup fails on a captured
variable, or on an expression node the describer does not support yet; extend it if a provider
needs one.

The startup check fails in these cases:

- no provider is registered for the question's type, or several are and the question has no
  `[FormOptions]`;
- the key named by `[FormOptions]` does not exist;
- an enum provider's enum differs from the property's enum;
- an enum provider is used on a reference ID or junction question, or a reference provider on
  an enum question;
- a `HierarchicalSelect` uses a flat provider, or another choice control uses a tree provider.

An archived reference item is not offered, unless it is the value already saved for this record.
In that case it is still shown and accepted. See [Reference data](reference-data.md).

## Step 6: Add validation

```csharp
[FormRequired("Enter the indication this product is seeking a licence for")]
[FormMaxLength(2000, "Indication must be 2000 characters or fewer")]
```

| Attribute                     | `RuleKind`  | Applies to                     | Passes when                                                                                          |
| ----------------------------- | ----------- | ------------------------------ | ---------------------------------------------------------------------------------------------------- |
| `FormRequired(message)`       | `Required`  | All controls                   | Text is not blank, an option is chosen, at least one checkbox is ticked, or a text list has an entry |
| `FormMaxLength(max, message)` | `MaxLength` | `Text`, `Textarea`, `TextList` | Text, or each `TextList` entry, is at most `max` UTF-16 code units, after trimming                   |
| `FormMaxItems(max, message)`  | `MaxItems`  | `Checkbox`, `TextList`         | At most `max` options are ticked or entries entered                                                  |
| `FormDistinct(message)`       | `Distinct`  | `TextList`                     | No entry repeats an earlier one, ignoring case; reported against each repeat                         |

How rules are applied:

- **Trimming.** Text is trimmed first, and whitespace-only counts as unanswered. `"   abc   "` is
  checked as `"abc"`.
- **Default length.** Without `[FormMaxLength]`, a `Text` answer and each `TextList` entry may have
  up to 2000 characters, and a `Textarea` answer up to 20000. `[FormMaxLength]` replaces the default,
  higher or lower. The defaults are in `ControlRules.DefaultMaxLength`.
- **Fixed order.** Rules run in a fixed order by kind: `Required`, then `MaxLength`, then
  `MaxItems`, then `Distinct`. Only the first failing rule is reported. The order of the attributes in the file
  does not matter, because .NET does not guarantee attribute order.
- **Optional questions.** A question without `[FormRequired]` is optional. Write "(optional)" in
  the label if the design shows it, as the therapeutic area page does.
- **One of each.** Each rule kind may appear once per question. A rule on a control it does not
  apply to fails the startup check.

The server also checks things that the attributes don't declare. You do not need rules for
these:

- every page question is present;
- no other keys are sent;
- each value has the right JSON shape;
- every selected value is an offered option.

Write messages in the GOV.UK error message style used in the screenshots: say what to do, for
example "Choose a BNF chapter" or "Enter the indication…".

### Adding a new rule kind

Only needed if the existing rules can't express what a page needs. Agree it with the team first.

1. Add the value to `RuleKind`.
2. Add a rule attribute in `Persistence/FormAnnotations/`, and its evaluation in `RuleEvaluator`.
   Give it a place in the fixed evaluation order, and list the controls it applies to.
3. Add the matching case to `isSatisfied` in `frontend/src/lib/dynamic-form/answers.ts`.
4. Add passing and failing cases to `rule-cases.json`. `Fixture_CoversEveryRuleKind` fails until
   you do.
5. Regenerate the OpenAPI spec (build the backend) and the client (`pnpm generate:api`), because
   `RuleKind` is part of the API.

## Pages that span entities

A page can hold questions from several entities. Put the same `[FormPage]` on each property. The example below is illustrative and is not a page in the current
design:

```csharp
[FormEntity]
internal sealed class SomeMedicineEntity
{
    [FormPage(MedicineFormLayout.ProductNames)]
    [FormField("some_medicine_entity.trade_name", "Trade name (optional)", FormControl.Text, Order = 10)]
    [FormMaxLength(200, "Trade name must be 200 characters or fewer")]
    public string? TradeName { get; set; }
    // ...
}

[FormEntity]
internal sealed class SomeOtherMedicineEntity
{
    [FormPage(MedicineFormLayout.ProductNames)]
    [FormField("some_other_medicine_entity.development_code", "Development code", FormControl.Text, Order = 20)]
    public string? DevelopmentCode { get; set; }
    // ...
}
```

The `names` page shows both questions, ordered by `FormField.Order`. One save writes both
tables, with a field audit row for each changed question.

## Conditional questions and pages

The worked example is `MedicinesDevelopmentBackground`. Each of its pages asks a Yes/No question
and reveals a follow-up question beneath one option.

### A question revealed on the same page

Put both questions on the same page, with the trigger first, and add `[FormShowWhen]` to the
follow-up:

```csharp
[FormPage(MedicineFormLayout.CoMarketing)]
[FormField(
    "medicines_development_background.is_co_marketed",
    "Is this product co-marketed?",
    FormControl.Radio,
    Order = 10
)]
[FormRequired("Select whether this product is co-marketed")]
public YesNoUnknown? IsCoMarketed { get; set; }

[FormPage(MedicineFormLayout.CoMarketing)]
[FormField(
    "medicines_development_background.co_marketing_company_name",
    "Co-marketing company name",
    FormControl.Text,
    Order = 20
)]
[FormShowWhen("medicines_development_background.is_co_marketed", YesNoUnknown.Yes)]
[FormRequired("Enter the co-marketing company name")]
[FormMaxLength(200, "Co-marketing company name must be 200 characters or fewer")]
public string? CoMarketingCompanyName { get; set; }
```

- **Where it is shown.** When the trigger is a `Radio`, the follow-up is shown beneath each of its
  values while that value is chosen, using the `Radios` component's conditional reveal. A
  follow-up with several values appears under each of them, and the page heading is the trigger's
  label. Otherwise the follow-up is shown as the next question on the page while the condition is
  met.
- **Rules only apply while it is shown.** A `[FormRequired]` follow-up is only required when it
  applies. For an optional follow-up, leave out `[FormRequired]`. It then shows as "Not yet
  provided" when it applies but is unanswered.
- **Several values** mean "any of": `[FormShowWhen(id, NhsServiceChangesRequired.CompleteTransformation, NhsServiceChangesRequired.SomeChange)]`.

### A page shown by an earlier page

Put `[FormPageShowWhen]` on the entity whose questions are on the page, naming the page with the
layout's constant. It covers the page and every question on it:

```csharp
[FormEntity]
[FormPageShowWhen(
    MedicineFormLayout.OriginatorDetails,
    "medicines_development_background.is_originator_company",
    YesNoUnknown.No
)]
internal sealed class MedicinesDevelopmentBackground { ... }
```

(Illustrative; the current design reveals the originator name on the same page.)

Set `NoneOf = true` to invert it: the page applies when the trigger's answer includes **none** of
the values. An unanswered trigger includes none, so the page applies until the trigger is
answered. For example, PIM and EAMS apply unless the technology status includes `Biosimilar`:

```csharp
[FormPageShowWhen(
    MedicineFormLayout.PimDesignation,
    "medicines_indication_detail.medicine_technology_status",
    MedicineTechnologyStatus.Biosimilar,
    NoneOf = true
)]
```

`NoneOf` is available on page conditions only, not on `[FormShowWhen]`.

### What happens to answers

- An answer that no longer applies is **cleared when the trigger's page is saved**, including
  answers on later pages and in other tables. Each cleared answer gets a field audit row.
- A conditional question must therefore be on a **nullable column** (or a junction or flags
  enum), so that it can be cleared.
- A page that does not apply is skipped by Back and Save and continue within its task. Opening it
  by URL returns 404.

### Rules for conditions

- The trigger is one of:
  - a `Radio`, `Select` or `Checkbox` on an enum or flags enum property. The values are members
    of the enum;
  - a `Radio`, `Select` or `Checkbox` on reference data whose entity has a `string Code`. The
    values are codes, such as `MhraProcedureTypeCodes.InternationalRecognition`, because IDs are
    not a contract. The codes are loaded with the answers on each request, and the page sends the
    browser the matching option IDs;
  - a `PrecisionDate`. The values are `DatePrecision` members, compared with the
    precision of the date entered.
- At least one value, with no duplicates.
- A `[FormShowWhen]` trigger is an earlier question on the **same page** (a lower
  `FormField.Order`).
- A `[FormPageShowWhen]` trigger is on an **earlier page** in form order (section, task, then
  page). The first page of a task can only be conditional when every other page of the task is
  conditional too, so that the whole task can be hidden. The task list then shows it as not
  applicable instead of linking to it. The validator does not check that the other pages depend on
  the first page's trigger, so make sure the task cannot be left with a hidden first page while a
  later page still applies, or the task list links to a page that returns 404.
- Conditions may chain: a question revealed by a question that is itself hidden is also hidden.

## Step 7: Bump the form version

Any change to a form entity's attributes needs a version bump: pages, IDs, labels, hints,
rules, option keys, order, or adding or ignoring a property. The bump tells clients holding an
old page to reload instead of saving against the new one.

1. Change `FormVersions.Medicine`, for example `2026.10.1` to `2026.10.2`.
2. Run the form model tests. `Model_ChangesRequireAVersionBump` fails and prints the new
   fingerprint.
3. Update `ExpectedVersion` and `ExpectedFingerprint` in the test.

If you change an attribute but forget the version, step 2 fails, which is the point of the test.

Changing an option provider's **query** changes the fingerprint (its description is included).
Changing reference data **rows** or labels does not.

## Startup checks

`FormModelValidator` runs when the API starts and in `MedicineFormModelTests.Model_IsValid`. It
reports every problem in one exception.

| Area         | Fails when                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                 |
| ------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Coverage     | A mapped scalar property has neither `[FormField]` nor `[FormIgnore]`, or has both. A `[FormIgnore]` reason is blank. A form attribute is on an unmapped property (other than a `[FormListSource]` one) or a navigation that is neither a junction nor a text list's collection                                                                                                                                                                                                                                                                                                                                                                                                            |
| Pairing      | `[FormField]` has no `[FormPage]`, or `[FormPage]` appears without `[FormField]`. A form attribute is on a class without `[FormEntity]`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| IDs          | A section, task, page or question ID is badly formed. A section ID is repeated in a layout, a task or page ID across layouts, or a question ID within the form. A page uses the reserved ID `task-list`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| Layout       | A section declares no tasks, or a task no pages                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |
| Order        | Two sections, two tasks in a section, two pages in a task, or two questions on a page have the same `Order`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                |
| Structure    | More than one `FormLayout` for a record type. A section, task or page title is blank. A `[FormPage]` names a page no layout declares. An entity has pages in more than one form, or has `[FormEntity]` but no questions                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| Controls     | The control does not suit the property type (see the table in step 4). A non-nullable column has no `[FormRequired]`. A `PrecisionDate`, `ActualMonth` or `ActualDate` has no `[FormDateEvent]`, or another control has one. Two date questions in one form use the same `[FormDateEvent]`. A `PrecisionDate`'s or `ActualDate`'s `[FormDateEvent]` has no `Name`. A `TextList`'s child has no `int` key, not exactly one `string` column, or a `DisplayOrder` that is not an `int?`. `[FormListSource]` is on a mapped property or a control other than `TextList`, names an unknown navigation, or names a kind whose enum the child has no single column of                             |
| Groups       | A group's question has a dotted ID, a control other than `Text`, `Textarea`, `PrefixedNumber` or `TextList`, `[FormPage]` or `[FormShowWhen]`; two of its questions share an ID or `Order`; `ItemKey` names no required, distinct, single-value question; a `TextList`'s entity has other than one string column; `ItemLabel` missing on a `Group`, or set on anything but a `Group`, `TextList` or multi-value `HierarchicalSelect`; `RemoveLabel` on anything but those, or `CheckAnswersAddLabel` or `ItemKey` on a control other than a `Group`; `[FormDistinct]` on anything but a `TextList` or a group's single-value question                                                      |
| Presentation | `PrefixedNumber` without `[FormValuePrefixes]`, or the attribute on another control, with a blank prefix, a prefix ending in a digit, a repeated prefix, a prefix that starts another, a negative `Digits` or a blank `Name`; `Placeholder` on a control other than `Select`, `HierarchicalSelect` or `PrefixedNumber`; `ChildLabel` or `ChildPlaceholder` on a control other than `HierarchicalSelect`; `AddAnotherLabel` on anything but a multi-value `HierarchicalSelect`, a `Group` or a `TextList`; `Width` on a control other than `Text` or `TextList`, or a character-count `Width` on a `TextList`; a `HierarchicalSelect` without `ChildLabel`                                  |
| Options      | A choice control has no provider registered for its type, or several and no `[FormOptions]`. A text control has `[FormOptions]`. The key is unknown. The enum provider's enum does not match the property, or the provider kind (enum, flat or tree) does not match the binding and control. A `HierarchicalSelect`'s reference entity has no `int? ParentId`                                                                                                                                                                                                                                                                                                                              |
| Rules        | A rule is on a control it does not apply to (including `[FormDistinct]` on anything but a `TextList`), or a rule kind appears twice                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| Rows         | The entity has no `int RevisionId` FK to `RecordRevision`. `RowSource = FirstSave` on an entity with other non-nullable columns                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |
| Conditions   | The trigger question is unknown, is not earlier on the same page (`[FormShowWhen]`) or on an earlier page (`[FormPageShowWhen]`), or is not a `Radio`, `Select` or `Checkbox` on an enum or on reference data with a `string Code`, or a `PrecisionDate`. A value is not a member of the trigger's enum (or `DatePrecision`), is not a non-blank code, is repeated, or there are none. A `[FormShowWhen]` question is on a non-nullable column. A `[FormPageShowWhen]` names a page its entity does not declare, or the first page of a task unless every other page of that task has a condition too, or a page has more than one. `[FormPageShowWhen]` on a class without `[FormEntity]` |

## Step 8: Test

- **`MedicineFormModelTests`**:
  - `Model_IsValid`;
  - the page order test (`Model_HasTheIndicationDetailsPagesInOrder`, or an equivalent for your
    section);
  - the fingerprint test (`Model_ChangesRequireAVersionBump`), which prints the whole scanned
    model when it fails.
- **`FormModelValidatorTests`**: if you add a startup check. It scans small test-only entities
  (`Scanning/ScanningTestEntities.cs`) against a test EF model.
- **`FormApplicabilityTests`** and **`ConditionCasesTests`**: if you change how conditions are
  evaluated or add a condition kind (add cases to `condition-cases.json` too).
- **`DateCasesTests`**: if you change the date format or the check against today (add cases to
  `date-cases.json` too).
- **`RegulatoryDateBindingTests`**: database tests of how a date answer is stored, updated,
  cleared and audited.
- **`RecordFormMhraServiceTests`**: database tests of the MHRA procedure and dates pages,
  including conditions on a reference code and on a date's precision.
- **`RecordFormServiceTests`**: database tests of the page query and save services, following
  the [walkthrough](record-creation-walkthrough.md).
- **`MedicineOptionProviderTests`**: if you added a provider.
- **`NextAndPreviousPage_FollowFormOrder`**: if you added a page at either end.

```sh
cd backend
dotnet test --filter-class "*RecordForms*"  # form model, scanner, rules and service tests
dotnet test                                 # everything
```

(This repo uses xUnit v3 on Microsoft Testing Platform: `--filter` silently runs no tests; use
`--filter-class` or `--filter-method`.)

You do not need to regenerate the OpenAPI spec or the frontend client for a new page: the page
travels as data through the existing DTOs.

Finally, try it locally. Create a medicine record, or open an existing one from the organisation
records table and select **Update record**. Both open the task list: choose your task and step
through to your page.

## Adding a new control

Needed when a page uses an input that no existing control covers. `ActualDate` is the
latest example. This touches both backend and frontend.

**Backend**

1. Add the value to `FormControl` (`Persistence/FormAnnotations/FormControl.cs`).
2. Add it to the control/type table in the scanner (`ControlRules.Allowed`) and, if needed,
   add a binding.
3. Describe its answer: the JSON shape it accepts, how it is normalised, and whether it has
   options or multiple values.
4. Add it to the controls that each relevant rule applies to.
5. Build the backend to regenerate the OpenAPI spec, then add fixture cases.

**Frontend**

1. Run `pnpm generate:api`.
2. Add a component in `components/DynamicForm/questions/` that takes `QuestionProps`:
   - `question`, `value`, `onChange`, `onBlur`, `error`, `disabled`;
   - `labelStyle` (`heading`, `lead` or `default`): pass `labelSizeFor(labelStyle)` to the shared
     field's `labelSize` or `legendSize`.
3. Register it in `questionRegistry.tsx`.
4. Describe its form value in `lib/dynamic-form/answers.ts` (`toFormValue` and `toAnswer`).
5. Add rendering, error and payload tests.

## Checklist

- [ ] Every mapped scalar property has `[FormField]` or `[FormIgnore("reason")]`
- [ ] The page is in its task in the form's layout; `[FormPage]` names it with the layout's constant
- [ ] `[FormEntity]` present, with the right `RowSource`
- [ ] Page ID is a unique slug; question IDs follow `entity.property` and are new
- [ ] `Order` values leave gaps and don't clash
- [ ] Control suits the property type; choice controls have a provider registered for their type (or `[FormOptions]` naming one)
- [ ] Rules added, with user-facing messages
- [ ] Follow-up questions have `[FormShowWhen]`, and conditional pages have `[FormPageShowWhen]`
- [ ] Hint added if the design has one
- [ ] `FormVersions.Medicine` bumped; `ExpectedVersion` and `ExpectedFingerprint` updated
- [ ] Form model and provider tests updated; `dotnet test` passes
- [ ] Page checked locally against the design
