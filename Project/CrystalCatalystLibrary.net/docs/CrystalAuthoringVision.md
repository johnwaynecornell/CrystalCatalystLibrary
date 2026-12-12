# Crystal authoring direction

This document records future design direction. The public customization guide describes the implemented APIs.

## Independent factories and initial styling

Factories can live in independent namespaces and assemblies, including application and third-party extensions. A small common base class could mark the discovery boundary. Generic specializations may be useful once concrete construction patterns emerge. Construction signatures can reflect explicit dependencies and ownership instead of requiring one universal signature.

Factories should remain convenient to call directly. Several factories can produce the same element type with different initial configuration, styling, providers, or drawing delegates. The resulting element continues to expose its normal public capabilities. A future live theme would have its own relationship and lifetime.

## Type metadata and approved catalogs

Candidate metadata can come from public CLR types, constructors, factory methods, properties, enums, capabilities, and delegate signatures. Names such as `CrystalButtonStyle`, `CrystalSplitterStyle`, and `CrystalTextEditorOptions` can suggest associations, with explicit overrides for special cases.

Reflection can generate candidates for review. Authors still need to approve construction policy, configurable properties, ownership, safe ranges, compatible providers and delegates, resource dependencies, and the property editor to use. Consider a reviewed JSON catalog with stable logical identifiers, associated types and factories, labels and categories, configuration associations, ranges, defaults, and supported capabilities. Catalogs could be associated with an assembly, embedded as resources, or registered explicitly. The accepted factory registry would control construction. Catalog entries would carry no blanket permission to construct arbitrary CLR types.

## Design Studio

A future Studio can consume public Crystal APIs, registered factories, and approved metadata. Type-based editors could cover Boolean values, enums, numbers, colors, dimensions, configuration records, cursor providers, and compatible drawing delegates. Specialized editors could refine the defaults. The Studio could also help authors discover, review, specialize, and approve candidate entries.

Keep catalog metadata, factory construction, intended configuration, and `ICrystalStatePersist` snapshots independent. A composition descriptor might associate factory identity, configuration, and state. The persistence interface would continue to describe meaningful state independently of CLR and factory identity.

Open questions include how stable logical identifiers are versioned, how factories declare dependencies and ownership, how editor specializations are selected, and how conflicts between catalog sources are resolved. CrystalList and additional application experience should inform those decisions.
