import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { Appearance } from '../core/appearance';
@Component({
  selector: 'app-qr',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `@if (image()) {
      <img
        [src]="image()"
        width="128"
        height="128"
        [alt]="
          ui.t('Signed ticket QR for venue verification', 'رمز التذكرة الموقّع للتحقق عند الدخول')
        "
      />
    } @else if (failed()) {
      <span class="small" role="alert">{{ ui.t('QR could not load.', 'تعذّر تحميل الرمز.') }}</span>
      <button class="button small" (click)="retry.update(increment)">
        {{ ui.t('Retry QR', 'إعادة تحميل الرمز') }}
      </button>
    } @else {
      <span class="small">{{ ui.t('Preparing QR…', 'تجهيز الرمز…') }}</span>
    }`,
  styles:
    ':host{display:block}img{display:block;background:white;width:128px;height:auto;aspect-ratio:1;max-width:100%;image-rendering:pixelated}',
})
export class Qr {
  readonly ui = inject(Appearance);
  readonly payload = input.required<string>();
  readonly image = signal('');
  readonly failed = signal(false);
  readonly retry = signal(0);
  readonly increment = (value: number): number => value + 1;
  private generation = 0;
  constructor() {
    effect(() => {
      this.retry();
      const payload = this.payload(),
        generation = ++this.generation;
      this.image.set('');
      this.failed.set(false);
      void import('qrcode')
        .then((qr) =>
          (qr.default ?? qr).toDataURL(payload, {
            errorCorrectionLevel: 'M',
            margin: 4,
            width: 256,
            color: { dark: '#000000', light: '#ffffff' },
          }),
        )
        .then((image) => {
          if (generation === this.generation) this.image.set(image);
        })
        .catch(() => {
          if (generation === this.generation) this.failed.set(true);
        });
    });
  }
}
