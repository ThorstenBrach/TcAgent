# Coding rules – example

<!-- Template: copy to <solution folder>\.tcagent\coding-rules.md and adapt.
     TcAgent presents this file to every agent before it first writes code.
     Keep it short and unambiguous - every rule costs context in every session. -->

## Names
<!-- With or without type prefixes (FB_, ST_, bReady, fSpeed ...) is the setting "Naming style" (TcAgent settings > Code
     style, or "namingStyle" in .tcagent\config.json) - no rule needed here. Add only what differs from it, e.g. a company
     prefix table. -->
- Names in PascalCase, descriptive, English; methods and properties without prefix.
- Enum values in PascalCase; internal variables start with `_` (e.g. `_state`).
- Global variables only in GVLs with `{attribute 'qualified_only'}`.

## Structure
- Every POU, method and property gets a `///` header comment (purpose; for FBs also sequence and error behavior).
- State machines as `CASE` over an enum, no bare numbers as states.
- No magic numbers – constants in `VAR CONSTANT` or a parameter GVL.
- Report errors via an error flag + error id (e.g. `Error` + `ErrorId`), never silently continue.
- No `ADR`/pointer code without a justification in a comment.

## Formatting
- Indent 2 spaces, never tabs; align `:=` in declaration blocks.
- Keywords in upper case, one statement per line.
- THEN, ELSE and ELSIF on their own line, never behind the condition.
- Every condition and every sub-condition in brackets: `IF (Ready) AND (NOT Error)`.
- Keep code symmetric: branches of one IF or CASE and pairs such as open/close are written the same way.

## Tests
- New FBs get a TcUnit test suite in the `Tests` folder (`tc_test_skeleton` names it in the project's style).
