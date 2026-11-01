# The Box Office — screen review

Reviewed 2026-11-01 after owner approval. Product screenshots use explicit test fixtures, not production records or measured business results.

| Screen | Desktop, English/light | Mobile, Arabic/dark |
| --- | --- | --- |
| Discover | [Open](screenshots/discover-desktop-light.png) | [Open](screenshots/discover-mobile-rtl-dark.png) |
| Event and seating | [Open](screenshots/event-desktop-light.png) | [Open](screenshots/event-mobile-rtl-dark.png) |
| Checkout | [Open](screenshots/checkout-desktop-light.png) | [Open](screenshots/checkout-mobile-rtl-dark.png) |
| My Tickets | [Open](screenshots/tickets-desktop-light.png) | [Open](screenshots/tickets-mobile-rtl-dark.png) |
| Organizer | [Open](screenshots/organizer-desktop-light.png) | [Open](screenshots/organizer-mobile-rtl-dark.png) |
| Login | [Open](screenshots/login-desktop-light.png) | [Open](screenshots/login-mobile-rtl-dark.png) |
| Register | [Open](screenshots/register-desktop-light.png) | [Open](screenshots/register-mobile-rtl-dark.png) |

Each screen also has `desktop-dark`, `desktop-rtl-light`, `desktop-rtl-dark`, `mobile-light`, `mobile-dark` and `mobile-rtl-light` captures in the same directory: 56 product captures total. All eight combinations were reviewed, alongside full-size desktop/light and mobile/RTL/dark images. The two styleguide captures and [English](screenshots/ticket-print-en.png)/[Arabic](screenshots/ticket-print-ar.png) print-media captures are additional.

Corrections from review: contain the mobile seating viewport; consolidate booking-conflict alerts; place the mobile QR in a full-width ticket stub; isolate numeric sold/capacity ratios in RTL; preserve organizer date widths in a scrollable named table region; keep the skip link clipped until focus; avoid initial-load heading focus framing; force readable white-paper tokens when printing from dark mode.

The seat layout deliberately stays physically LTR in both languages. Arrow keys follow seat geometry, not document direction. Small dense seat controls have zoom and a native row/seat picker alternative. The sales chart has a text/table alternative. Automated axe checks do not replace manual screen-reader evaluation. Browser/SQL evidence and remaining limits are in [evidence 004](../evidence/004-product-screens.md).
