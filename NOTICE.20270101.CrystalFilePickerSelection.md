# CrystalFilePicker selection policies — 2027-01-01

This coordinated change depends on JWCEssentials
`feature/crystal-file-picker-selection`. NewLib's corresponding branch
consumes the plural selection event. Synchronize all three branches and
rebuild managed dependencies in JWCEssentials → CrystalCatalystLibrary →
NewLib order through NewAge. No new native or manifest requirement.

Single-file Open/Save constructor and event remain valid. The chooser
offers opt-in directory and multiple Open, a synthetic current-directory
row and logical choice independently of inspection. See
[CrystalFilePicker](docs/CrystalFilePicker.md) for examples and smoke steps.
