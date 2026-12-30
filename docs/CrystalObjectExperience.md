# Crystal Object Experience

*Version 0.1 — Constructive Foundations*\
*December 30, 2026 · Living design note*

## 1. Purpose

Crystal Object Experience (COE) describes an approach to composing graphical
applications within the CrystalCatalyst and NewAge ecosystems.

Its aim is to make meaningful objects natural to discover, inspect, manipulate,
navigate, preserve and exchange, while retaining the freedom of the application
composer.

It emerges from practical development across CrystalCatalyst, JWCEssentials and
NewLib rather than prescribing an entirely new graphical framework.

This is an evolving design philosophy, not a formal specification or a
requirement that every existing implementation conform to it.

## 2. Foundational principle

> **Capabilities are offered. Authority is delegated. Composition determines
> behavior.**

A component may supply capabilities without presuming authority over the
application in which it participates.

Through constructive authoring, the composer establishes relationships between
elements, semantic values, services and presentations.

The composer retains authority over those relationships.

## 3. Constructive authority

Constructive authoring makes the application composer an active participant in
establishing its behavior.

A composer may:

- Construct elements directly.
- Compose existing elements into more sophisticated offerings.
- Provide services and interaction policies.
- Select or replace presentation providers.
- Delegate authority to a Factory.
- Establish appropriate defaults.
- Specialize or withdraw previously supplied capabilities.

Centralized application policies are compatible with constructive authority when
they are deliberately introduced by the composer.

Top-down control is therefore a possible extension of constructive authoring,
not an architectural requirement.

Constructive authority concerns the establishment of responsibilities, not the
centralization of their implementation.

Several distinct responsibilities may be allocated through composition:

| Responsibility | Concern |
| --- | --- |
| Semantic authority | The meaning, validation and commitment of authoritative values. |
| Interaction authority | The actions made available to the user and how interaction is routed. |
| Presentation responsibility | The graphical representation of meaningful objects and their state. |
| Resource ownership | The acquisition, borrowing, withdrawal and release of resources. |

The composer determines where these responsibilities reside. Their fulfillment
may be distributed among semantic objects, elements, specialized providers,
services and Factories.

UI authority describes responsibility for interaction and composition. It does
not, by itself, constitute a security or permission enforcement mechanism.

## 4. Semantic objects and Crystal elements

A semantic object represents something meaningful within the application's
domain.

Examples include:

- A palette.
- An SVG definition.
- A geometric transformation.
- An artistic treatment.
- An image-processing operation.
- A document configuration.

A Crystal element provides some aspect of the graphical experience.

Examples include:

- A text editor.
- A slider.
- A list.
- A tab collection.
- A popup.
- A graphical parameter editor.

The semantic object and its presentation are distinct.

```text
                 Semantic object
           Identity · Meaning · Value
                      |
        +-------------+-------------+
        |             |             |
       Edit        Exchange       Execute
  Presentation    Interchange    Computation
```

A semantic object may have multiple presentations, participate in independent
computations and be exchanged without its graphical representation.

This separation preserves the usefulness of semantic values beyond the
application that originally introduced them.

## 5. The authoritative value

A presentation should not unnecessarily introduce competing authoritative state.

A slider may represent a bounded projection of an unrestricted numerical
parameter. A composite editor may expose individual members of an immutable
structured value. A palette editor may present distributed stops at their
resolved positions without discarding the original authoring intent.

Each is a fulfillment of interaction against an authoritative value.

Presentation state remains appropriate where it serves the experience:

- Selection.
- Focus.
- Scroll position.
- Expansion state.
- Uncommitted drafts.
- Interaction preferences.

Such state should remain distinct from the semantic meaning of the object.

The relationship between committed values and uncommitted drafts should be
explicit. Synchronization, validation, commitment and draft withdrawal are
distinct responsibilities.

The existing [composable parameter editor contracts](../Project/CrystalCatalystLibrary.net/docs/CrystalParameterEditors.md)
illustrate this distinction: an editor borrows its parameter and owns its
presentation; it can synchronize with committed state, withdraw a draft and
propose a validated value through a composer-supplied write policy.

## 6. Contextual capabilities

Objects and elements may offer meaningful actions according to their
capabilities.

| Object | Potential actions |
| --- | --- |
| Text | Select, copy, cut, paste |
| Palette | Edit, select, save, load, exchange |
| SVG geometry | Inspect, replace, edit, exchange |
| Document | Navigate, duplicate, rename, close |
| Operation | Configure, restore, preview, apply |

Not every object must fulfill every action.

A contextual presentation may be constructed when invoked, allowing its
contents to reflect the current object, application state and available
services.

Contextual actions belong to the experience of an object, but need not belong
to the implementation of that object. A composer may offer clipboard
interchange for a palette without requiring the palette's semantic definition
or editor to know about the system clipboard.

The composer determines how these actions are presented and which are
available.

Contextual behavior should be discoverable through appropriate pointer and
keyboard interaction. It should respect focus, selection, read-only state and
existing interaction ownership.

A context menu is an offering of suitable actions, not an assertion of
authority over its host.

Construction callbacks deliberately supplied by the composer are a natural
starting point for contextual presentations. More formal provider contracts
should emerge from practical requirements rather than from this document.

## 7. Navigation and realization

Collections and hierarchical structures benefit from separating logical
identity from their realized presentation.

[CrystalList](../Project/CrystalCatalystLibrary.net/docs/CrystalList.md) and
[CrystalTabs](../Project/CrystalCatalystLibrary.net/docs/CrystalTabs.md)
already provide practical specimens of this distinction through stable
identity, selection and Acquire/Release lifecycles.

Future offerings, including hierarchical navigation, should explore these
established principles before introducing competing infrastructure.

```text
Logical objects
    Stable logical identities and relationships
        |
Navigation state
    Selection, ordering and expansion
        |
Realization
    Acquire and present required elements
        |
Withdrawal
    Release interaction and resources when no longer needed
```

The presentation may change without disturbing the identity or meaning of the
logical object.

Stable logical identity does not imply persistent identity across application
sessions. Persistent semantic identifiers may be supplied where the domain
requires them.

### Delegated lifetime

An acquired presentation may participate in an interaction hierarchy without
acquiring ownership of its semantic object.

Presentation withdrawal should release interaction, subscriptions and owned
resources without unnecessarily disturbing authoritative semantic state.

Composition should make ownership and lifetime responsibilities explicit,
including what is borrowed, what is owned and who is responsible for withdrawal
and release.

## 8. Persistence and interchange

Objects should remain meaningful beyond their immediate graphical context.

Semantic persistence should preserve authoring intent, not merely capture a
presentation or its current computational realization.

JSON interchange provides an established example.

An authored palette can be:

- Created in CrystalImageLab.
- Saved in a file.
- Exchanged through a clipboard.
- Edited in an ordinary text editor.
- Authored by an independent developer or AI.
- Restored on another supported platform.
- Applied to a different artistic object.

Transport should remain independent of semantic interpretation.

The [extensible clipboard](../Project/CrystalCatalystLibrary.net/docs/CrystalClipboard.md)
provides a practical specimen: a consumer supplies semantic format identity and
fallback preferences, while CrystalCatalyst provides format discovery, native
mapping, byte transport and clipboard ownership.

Restoration should validate intended values before committing them to
authoritative state, with the configuration owner determining the appropriate
application policy.

Validation before commitment does not necessarily imply transactional
restoration. Coordinated application, rollback and notification policies remain
the responsibility of the configuration owner.

## 9. Presentation and visual identity

Crystal Object Experience does not prescribe a particular theme.

Ion, the emerging CrystalImageLab visual identity, is one possible fulfillment.

Its development should nevertheless exercise the following principles:

- Meaningful visual grouping.
- Consistent interaction vocabulary.
- Discernible object boundaries.
- Accessible contextual actions.
- Adaptive use of available screen space.
- Clear feedback for invalid, pending and unavailable states.
- Appropriate customization without unnecessary visual complexity.

A graphical application's character should emerge from the relationship between
its objects, their interaction and their presentation.

Stylization should strengthen that relationship.

## 10. The role of Factory

Factory construction may eventually offer convenient composition of semantic
objects, graphical elements, services and interaction policies.

A Factory can provide established defaults while preserving the composer's
ability to specialize the resulting experience.

However, the Crystal Object Experience does not depend upon a particular
Factory implementation.

Direct constructive authoring remains a first-class approach.

Factory interfaces and plugin contracts should emerge through demonstrated
requirements rather than being prescribed prematurely by this document.

## 11. Architectural restraint

This document does not presently prescribe:

- A universal Crystal object interface.
- A common graphical control base class.
- A global UI authority manager.
- A mandatory contextual-action registry.
- A universal persistence framework.
- A particular dependency-injection mechanism.
- A specific Factory interface.
- A mandatory graphical theme.

These may be investigated individually if practical development demonstrates
that they provide meaningful benefit.

A shared philosophy does not necessarily require a shared implementation.

## 12. Established specimens and emerging directions

| Offering | Contribution | Status |
| --- | --- | --- |
| Described parameters | Authoritative semantic values | Established |
| Composable parameter editors | Specialized presentation | Established |
| CrystalList | Logical collection realization | Established |
| CrystalTabs | Identity and content navigation | Established |
| CrystalPaletteEditor | Composite semantic editing | Established |
| Semantic JSON | Persistence and restoration | Established |
| Extensible clipboard | Independent interchange | Established |
| Contextual action providers | Delegated interaction | Proposed |
| Hierarchical navigation | Structural discovery | Proposed |
| Crystal file picker | Persistent object discovery | Proposed |
| Ion stylization | Coherent visual presentation | Planned |
| CatalystFactory | Reusable constructive composition | Future |

These statuses describe the state of practical specimens and directions at
Version 0.1, rather than promising a particular implementation or release
sequence. Established offerings do not imply that every possible fulfillment of
their contribution is already provided.

## 13. Evolution

Crystal Object Experience should evolve alongside actual applications and
reusable infrastructure.

Successful specimens may clarify its principles. New applications may expose
limitations or suggest refinements. Neither the terminology nor the proposed
architecture should become a barrier to useful development.

The objective is not uniformity for its own sake.

It is coherence without unnecessary restriction.

> **The object carries meaning.**\
> **The element offers interaction.**\
> **The composer creates the experience.**
