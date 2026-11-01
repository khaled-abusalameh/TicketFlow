import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Appearance } from '../core/appearance';
import { Icon } from '../shared/icon';
@Component({
  selector: 'app-styleguide',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: ` <div class="wrap">
    <header class="page-head rule">
      <span class="eyebrow">TICKETFLOW / FIELD NOTES 01</span>
      <h1>{{ ui.t('THE BOX OFFICE.', 'شباك التذاكر.') }}</h1>
      <p class="muted">
        {{ ui.t('Paper. Ink. A seat with your name on it.', 'ورق. حبر. ومقعد إلك.') }}
      </p>
    </header>
    <section class="section stack" aria-labelledby="palette">
      <div class="section-head">
        <h2 id="palette">{{ ui.t('01 / Palette', '٠١ / الألوان') }}</h2>
        <p class="muted">{{ ui.t('Two settings. One identity.', 'مظهرين. هوية وحدة.') }}</p>
      </div>
      <div class="swatches">
        @for (color of colors; track color) {
          <div>
            <div class="swatch" [style.background]="'var(--' + color + ')'"></div>
            <span class="eyebrow">{{ color }}</span>
          </div>
        }
      </div>
    </section>
    <section class="section rule stack">
      <h2>{{ ui.t('02 / Type & voice', '٠٢ / الخط والصوت') }}</h2>
      <p class="specimen display">{{ ui.t('GOOD NIGHTS. REAL SEATS.', 'ليلتك إلها مقعد.') }}</p>
      <p>
        {{
          ui.t(
            'A late set under an open sky. Doors at seven. Bring your people.',
            'موسيقى تحت السما. الأبواب بتفتح عالسبعة. جيب ناسك.'
          )
        }}
      </p>
      <span class="eyebrow">BARLOW CONDENSED + IBM PLEX SANS ARABIC</span>
    </section>
    <section class="section rule stack">
      <h2>{{ ui.t('03 / Actions & feedback', '٠٣ / الأفعال والتفاعل') }}</h2>
      <div class="row">
        <button class="button primary" (click)="confirmed.set(true)">
          {{ ui.t('Choose your seat', 'اختار مقعدك') }}<app-icon /></button
        ><button class="button" (click)="confirmed.set(false)">
          {{ ui.t('Start again', 'ابدأ من جديد') }}</button
        ><button class="button" disabled>{{ ui.t('Unavailable', 'غير متاح') }}</button
        ><button class="button primary" disabled aria-busy="true">
          {{ ui.t('Confirming…', 'عم نأكد…') }}
        </button>
      </div>
      <p class="notice success" role="status">
        {{
          confirmed()
            ? ui.t('Your selection is confirmed.', 'تم تأكيد اختيارك.')
            : ui.t('Try the primary action above.', 'جرّب الزر الأساسي فوق.')
        }}
      </p>
      <p class="notice error">
        {{
          ui.t(
            'Seat B14 was just taken. Choose another seat.',
            'حدا سبقك على المقعد B14. اختار مقعد ثاني.'
          )
        }}
      </p>
      <div class="row">
        <span class="badge success">✓ {{ ui.t('Confirmed', 'مؤكّد') }}</span
        ><span class="badge gold">{{ ui.t('Held for you', 'محجوز إلك') }}</span
        ><span class="badge">{{ ui.t('Sold out', 'نفدت التذاكر') }}</span>
      </div>
    </section>
    <section class="section rule stack">
      <h2>{{ ui.t('04 / Fields', '٠٤ / الحقول') }}</h2>
      <div class="form-grid">
        <label class="field" for="guide-name"
          >{{ ui.t('Your name', 'اسمك')
          }}<input
            id="guide-name"
            autocomplete="name"
            [placeholder]="ui.t('How should we call you?', 'شو نناديك؟')" /></label
        ><label class="field" for="guide-email"
          >{{ ui.t('Email address', 'البريد الإلكتروني')
          }}<input
            id="guide-email"
            type="email"
            value="sam"
            aria-invalid="true"
            aria-describedby="guide-error"
          /><span id="guide-error" class="field-error">{{
            ui.t('Enter a valid email address.', 'أدخل بريد إلكتروني صحيح.')
          }}</span></label
        >
      </div>
    </section>
    <section class="section rule stack">
      <h2>{{ ui.t('05 / Ticket anatomy', '٠٥ / تفاصيل التذكرة') }}</h2>
      <div class="ticket">
        <div class="ticket-main">
          <span class="eyebrow">{{ ui.t('ADMIT ONE · SAMPLE', 'دخول لشخص واحد · نموذج') }}</span>
          <h2>AMMAN<br />AFTER HOURS</h2>
          <div class="row"><span>The Courtyard, Abdali</span><bdi>B14 / STALLS</bdi></div>
          <span class="amount">{{ ui.money(35) }}</span>
        </div>
        <div class="ticket-stub">
          <app-icon name="ticket" /><span class="display" style="font-size:44px">B14</span
          ><small>{{ ui.t('Sample only', 'نموذج فقط') }}</small>
        </div>
      </div>
    </section>
    <section class="section stack">
      <h2>{{ ui.t('06 / Waiting & empty states', '٠٦ / الانتظار والحالات الفارغة') }}</h2>
      <div
        role="status"
        aria-busy="true"
        [attr.aria-label]="ui.t('Loading event', 'تحميل الفعالية')"
        class="stack"
      >
        <div class="skeleton short"></div>
        <div class="skeleton"></div>
      </div>
      <div class="empty">
        <h3>{{ ui.t('Your next night is waiting.', 'ليلتك الجاية ناطرتك.') }}</h3>
        <p class="muted">
          {{
            ui.t(
              'Your tickets will live here after your first booking.',
              'تذاكرك رح تكون هون بعد أول حجز.'
            )
          }}
        </p>
      </div>
    </section>
  </div>`,
  styles: `
    .swatches {
      display: grid;
      grid-template-columns: repeat(6, 1fr);
      gap: 16px;
    }
    .swatch {
      height: 100px;
      border: 1px solid var(--line);
      margin-bottom: 12px;
    }
    .specimen {
      font-size: clamp(40px, 6vw, 72px);
      line-height: 1.1;
    }
    .form-grid {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 32px;
    }
    @media (max-width: 600px) {
      .swatches {
        grid-template-columns: repeat(3, 1fr);
      }
      .form-grid {
        grid-template-columns: 1fr;
      }
    }
  `,
})
export class Styleguide {
  readonly ui = inject(Appearance);
  readonly confirmed = signal(false);
  readonly colors = ['paper', 'ink', 'action', 'gold', 'success', 'line'];
}
