# Accessibility record, P1 (AC-P1-13)

Internal draft. Target: WCAG 2.2 AA (NF-A11Y-01, NF-A11Y-02).

## Automated scan (done)

`tests/DataDictionary.E2E.Tests/AccessibilityTests.cs` runs axe (WCAG 2.0/2.1/2.2 A and AA rules plus best practice) on every main page and fails on any **serious or critical** finding. Latest results are in `docs/evidence/p1/axe-p1.md`.

Pages scanned: Home, object list, field list, reference data lists (data types, classification, glossary), reference data add dialog, new object form, object Details, Structure and Tree tabs, new field form, and the field form with the personal-data fields shown.

Result at sign-off: **no serious or critical findings on any page.** One moderate finding remains on every page (`landmark-unique`, the side menu landmark). It comes from how the MudBlazor menu component names its landmark; it is recorded here and not hidden.

### Problems the scan found and I fixed

| Finding | Fix |
|---|---|
| No main landmark; page content outside landmarks | Page content is now inside `<main id="main-content">`; a "Skip to main content" link is the first item on every page |
| Dialog had no accessible name (MudBlazor renders `role="dialog"` without one) | The dialog now has a visible heading, and `wwwroot/tree.js` points the dialog at it with `aria-labelledby` (workaround for a MudBlazor gap) |
| Low text contrast on shaded section titles and hints | Darker text on the tinted bands |
| Low contrast of warning, success, error and info text | Darker status colours in the theme |
| Links inside text distinguishable by colour alone | Links inside page content are underlined |
| Object tree could not be used from the keyboard and had no tree roles | MudBlazor's tree view has no keyboard support or ARIA roles, so it was replaced by `ObjectTreeView` following the WAI-ARIA tree pattern: one tab stop, Up and Down arrows move, Right opens or enters, Left closes or goes to the parent, Home and End, Enter or Space selects |
| Stylesheet and script files returned 401 to a signed-out visitor | Static files are public (`AllowAnonymous`) |

Two scan results are not defects and are handled in the test: the grid's own loading bar has no name while it is loading (the test waits until loading finishes), and a notification measured while it is still fading in looks low-contrast (the test waits for the fade).

## Keyboard test (done)

`NF_A11Y_02_The_object_tree_can_be_used_from_the_keyboard` focuses the tree, moves to a field with the arrow keys, opens it for editing with Enter, and uses Left and Right to go to the parent and close or open it.

## Manual checklist (NOT yet done: needs a person, ideally with a screen reader)

Automated tools find roughly a third of accessibility problems. These checks are for the owner or a tester before P1 is signed off. Tick and date each one.

- [ ] Keyboard only: sign in, open an object, add a field, save it, delete it. Focus is always visible and never trapped. Tab order follows the visual order.
- [ ] Keyboard only: reference data dialog opens, focus moves into it, Escape closes it, focus returns to the button that opened it.
- [ ] Screen reader (NVDA with Edge or Chrome): the page title, headings, form labels, error messages with their rule IDs, the tree, the tabs and the grid are announced sensibly. Saved and error notifications are announced.
- [ ] Zoom to 200% and to 400% wide window: no content lost or overlapping; forms reflow to one column; no horizontal scrolling except for wide tables.
- [ ] Windows high contrast mode: text, borders and focus outlines remain visible.
- [ ] Errors: every rule error is next to the field, says what is wrong and how to fix it, and does not rely on colour alone.
- [ ] Small type: at the smaller font size, check readability with the people who will use it. If anyone struggles, increase the base size in `MainLayout.razor` (one setting).
- [ ] Touch: buttons and links are large enough to tap on a tablet.

## Known limitations

- The grid (MudBlazor) shows a progress bar without a name while loading. It is transient and owned by the component.
- The side menu landmark finding above (moderate).
- Not yet tested with a screen reader (see the checklist).
