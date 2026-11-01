import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Appearance } from '../core/appearance';
@Component({
  selector: 'app-not-found',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<div class="wrap section">
    <div class="empty">
      <span class="eyebrow">404 / OFF THE PROGRAMME</span>
      <h1>{{ ui.t('WRONG DOOR.', 'الباب الغلط.') }}</h1>
      <p>
        {{
          ui.t(
            'This page isn’t on tonight’s programme. Let’s get you back to the good stuff.',
            'هاي الصفحة مش عالبرنامج. خلّينا نرجعك عالليالي الحلوة.'
          )
        }}
      </p>
      <a routerLink="/" class="button primary">{{
        ui.t('Back to the programme', 'ارجع للبرنامج')
      }}</a>
    </div>
  </div>`,
})
export class NotFound {
  readonly ui = inject(Appearance);
}
