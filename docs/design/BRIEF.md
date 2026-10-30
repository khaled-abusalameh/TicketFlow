# TicketFlow — The Box Office

**Status: proposed; awaiting owner approval.** This is the approval gate requested in the project brief. Product tokens, the styleguide and product screens start only after approval.

## Concept

**A neighbourhood box office brought online: bold concert posters lead you to a precise seat choice, and your purchase becomes a ticket worth keeping.**

The visual metaphor is a printed programme, a numbered ticket stub and an auditorium seating chart. The mood is warm, assured and slightly rebellious: big type, paper, ink, clear rules and generous margins. The interface should feel like a place that knows its venue and respects your time.

The name stays **TicketFlow**. The opening editorial line is **“GOOD NIGHTS. REAL SEATS.”** / **“ليلتك إلها مقعد.”** It sits beside actual upcoming events and dates, with booking available immediately.

## Composition and content

Discover opens as an asymmetric programme: one featured event occupies roughly two thirds of the desktop width; a narrower column carries the next dates. A ruled event list follows, with date, venue, price and availability aligned for scanning. Featured space reflects editorial priority; other events remain easy to compare.

Event details put the event identity above a large, legible seating plan and a compact booking summary. Checkout becomes quieter: chosen seat, exact price, remaining hold time and one clear payment action. My Tickets uses the stub as a useful object, with event, date, seat and a genuine QR once the ticket is ready. The organizer workspace uses compact rows, aligned numbers and informative charts.

Illustrative demo copy, to become dated seed events after approval:

| Event | Venue | Starting price | Tone |
| --- | --- | --- | --- |
| Amman After Hours / عمّان بعد العتمة | The Courtyard, Abdali | JOD 35.000 | A late set under an open sky |
| Salt Sessions / جلسات السلط | The Old House, Salt | JOD 22.000 | Close seats, acoustic voices |
| Red Sand Live / موسيقى على الرمل | Wadi Rum Camp Stage | JOD 48.000 | A desert stage after sunset |

These are fictional portfolio events. Seed dates must remain upcoming when a fresh demo is created. Product copy stays specific: **“Choose your seat” / “اختار مقعدك”**, **“Held for you” / “محجوز إلك مؤقتاً”**, **“Seat B14 was just taken. Choose another seat.” / “حدا سبقك على المقعد B14. اختار مقعد ثاني.”**

## Palette

Light and dark are independently composed. Colours below are proposed design values, not implemented tokens.

| Role | Light | Dark | Reason |
| --- | --- | --- | --- |
| Page | Paper `#F4EBDD` | Night green `#15231E` | A warm programme by day; a subdued venue interior by night |
| Raised surface | Paper `#F4EBDD`, separated by rules | Stage green `#20342C` | Distinguish working layers without making every object a floating card |
| Primary text | Ink `#1C2623` | Warm chalk `#F3E8D8` | Strong, comfortable reading and recognisable printed character |
| Secondary text | `#59655E` | `#BAC7BC` | Dates and supporting details stay readable |
| Primary action | Ticket red `#B33D28`, paper label | Marquee gold `#E8B34F`, night label | A decisive booking action that fits each setting |
| Your selected seat | Gold `#E6B84A`, ink check | Gold `#E8B34F`, night check | A personal selection stands apart from other people's holds |
| Success | Box-office green `#24634C` | `#8DCBA6` | Confirmed states always include a label or checkmark |
| Error | Ticket red `#B33D28` | `#F29A81` | Recoverable errors have clear text and an action |
| Essential boundary | `#897F70` | `#718579` | Inputs and map controls remain identifiable |

Calculated sRGB contrast: ink/paper **13.16:1**, secondary text/paper **5.16:1**, paper/red action **4.92:1**, ink/gold **8.38:1**; dark text/surface **10.92:1**, dark secondary/surface **7.54:1**, night/gold action **8.51:1**. Essential boundaries are **3.33:1** against paper and **3.36:1** against the dark raised surface. These calculations validate these exact pairs only; implemented hover, focus, disabled, image and chart states still require inspection.

Focus uses a strong ink or gold outer outline with a contrasting separating gap. Seat availability combines colour, shape and text: available outline, your checked selection, another customer's patterned hold, sold cross. Error and action red are distinguished by context and labels.

## Typography

**Barlow Condensed 700/800** is the Latin display face: its narrow, upright rhythm makes event names feel like a concert bill and leaves room for dates. **IBM Plex Sans Arabic 400/500/600/700** carries Arabic headings and the bilingual reading/UI text: clear Arabic forms and measured weights support sustained reading and dense controls. Arabic keeps its natural shaping; no forced condensation or letter spacing.

Proposed hierarchy: display 88/56/40 px across wide/tablet/mobile layouts; section headings 32/28/24; body 16–18; metadata 14. Arabic headings may wrap naturally and use a less compressed line height. Body line height starts at 1.5 for English and 1.75 for Arabic, then gets reviewed with real copy. Numbers align in tables; seat identifiers use bidirectional isolation. Currency formatting preserves JOD's three fractional digits.

Self-host only the used font files and retain their notices. Both families publish SIL OFL 1.1 licences: [Barlow Condensed](https://github.com/google/fonts/blob/main/ofl/barlowcondensed/OFL.txt), [IBM Plex Sans Arabic](https://github.com/google/fonts/blob/main/ofl/ibmplexsansarabic/OFL.txt). Font loading must reserve sensible metrics and avoid moving the seat/checkout controls.

## Geometry, spacing and elevation

- **Spacing:** 4, 8, 12, 16, 24, 32, 48, 64, 96 px. Compact table cells use 8–12; forms 16–24; event sections 48–96. Large whitespace separates decisions, while closely related facts stay together.
- **Grid:** up to 1,200 px of content; twelve desktop columns, six tablet columns and a single mobile reading column. Side gutters start at 16 px on mobile, 24 on tablet and 40 on wide screens. Long Arabic titles and 200% zoom must reflow.
- **Radius:** 0 for posters, tables and the ticket body; 4 px for controls; 8 px for dialogs. Circular geometry belongs to seat markers and functional symbols. Ticket notches and perforations are purposeful details.
- **Elevation:** level 0 is flat with rules; level 1 is a small 2 px paper offset on the ticket only; level 2 is a restrained 8 px / 24 px overlay shadow. Dark overlays primarily use surface contrast and a visible edge. Hover does not lift every item.
- **Icons:** one custom SVG family on a 24 px grid, consistent 1.75 px strokes, with accessible names on actions. Decorative perforations and icons stay out of the accessibility tree.

## Motion and signature moment

The signature interaction is a **ticket tear** after the server confirms payment: the confirmation stub separates along its perforation, moves a short distance and settles in about 420 ms. The event and seat remain readable throughout. A ticket still being generated clearly says **“Payment confirmed. Preparing your ticket.” / “تم الدفع. عم نجهّز تذكرتك.”** A decorative barcode never pretends to be a valid QR.

Ordinary control feedback takes 120–160 ms; a drawer takes roughly 220 ms. Animate transforms and opacity; avoid moving surrounding content. A seat changed by another customer gets one brief outline change with a readable update. No endless pulsing, countdown shaking, scroll hijacking or delayed access to controls.

Reduced motion removes the tear and spatial travel, leaving an immediate, equally clear confirmation. The hold timer derives from server time; announcements occur at meaningful thresholds and expiry rather than every second.

## Seat map, RTL and accessible interaction

The 500+ seat map has a labelled stage, clear aisles, zoom controls, a persistent legend and a row/seat picker as an equivalent alternative. Keyboard navigation uses a single entry point, spatial arrow navigation, Home/End and Enter/Space to select, following the [WAI-ARIA grid pattern](https://www.w3.org/WAI/ARIA/apg/patterns/grid/). Every seat exposes its row, number, price and state. Focus remains visible as the view moves. Map performance and assistive-technology behaviour must be tested before delivery.

Arabic mirrors navigation, reading flow and summary placement using logical layout properties. **The physical venue map stays geographically identical** in both languages; seat B14 does not move to the other side of the stage. Arrow navigation follows the visible map. Seat codes and mixed-script event names remain unambiguous.

Controls target at least 44×44 px. A dense overview may show smaller seat marks, but booking must also be possible through a comfortably sized zoomed target and the row/seat picker. Page zoom stays enabled. On mobile, the summary sits below the map with a compact action bar that does not obscure focused content or device safe areas.

## Screen intent and complete states

| Surface | Core decision | Loading, empty and failure treatment |
| --- | --- | --- |
| Discover | Which night is worth booking? | Poster/list-shaped skeleton; useful filter reset when no events match; retry that preserves filters |
| Event + map | Which available seat do I want? | Stable stage/map footprint; explicit sold-out state; reconnect message and refreshed availability after interruption |
| Checkout | Confirm this seat at this price | Visible amount and hold deadline; in-flight payment feedback; expired hold returns to seat choice; retry preserves payment identity |
| My Tickets | Find and present my ticket | Stub-shaped skeleton; preparing/ready states; an empty collection points to upcoming events; download errors have a retry |
| Organizer | How are my events selling? | Paid revenue, tickets sold and sell-through with definitions; sales-over-time chart and tier table; meaningful zero state and export progress |
| Login/Register | Sign in and return to my task | Persistent labels, password-manager support, inline errors plus focusable summary; pending state; return destination preserved |

Charts share the palette, labelled axes and an accessible data table. Currency totals stay separate. Organizer numbers must come from actual server data; no decorative percentage increases. Screens will be reviewed at 375, 768 and 1440 px, in both themes and both directions, with keyboard, 200% zoom, reduced motion and long-content cases. No product screen is considered delivered before screenshot review and fixes.

## Five reference ideas, described in words

1. **A two-ink concert poster on a venue wall:** a tall headline fills one edge, an oversized date anchors the opposite corner, and the supporting lineup follows a precise baseline. Borrow the confidence of its typography and unequal proportions.
2. **A numbered box-office stub:** the event name, seat and serial occupy different but deliberate zones. A perforated line and two small edge notches identify the part you keep. Borrow its information hierarchy and tactile silhouette.
3. **A printed auditorium plan:** the stage has one unmistakable orientation, aisles create calm gaps, and each row can be located immediately. Borrow its spatial clarity before adding any movement.
4. **A small venue's monthly programme:** one special evening gets a larger announcement, while the remaining dates form a compact, beautifully aligned list. Borrow its editorial judgement and useful density.
5. **A door manager's sales ledger:** ruled rows, aligned amounts, visible subtotals and a narrow notes margin help someone make quick decisions. Borrow that working rhythm for the organizer dashboard.

## Research and approval boundary

The UI/UX skill's automated product recommendation did not fit this concept and was not persisted. Its style search supported asymmetry and strong typography; Angular searches returned no verified match. Framework implementation will follow the project's Angular requirements and official documentation. The palette, composition and type pairing above are a bespoke proposal, with independently calculated contrast and primary-source font/grid references.

Approval accepts this **Box Office** direction, palette, type pairing, bilingual treatment and ticket-tear concept. It unlocks design tokens and `/styleguide` first, then the six product areas and their screenshot review. Changes to these decisions can be made here before implementation.
