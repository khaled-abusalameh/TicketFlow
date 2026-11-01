import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { Appearance } from '../core/appearance';
import { SalesDay } from '../core/contracts';
@Component({
  selector: 'app-sales-chart',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="chart-heading row between">
      <h3>{{ ui.t('Sales, day by day.', 'المبيعات، يوم بيوم.') }}</h3>
      <span class="small muted"
        >{{ ui.t('30 UTC calendar days', '٣٠ يوم حسب UTC') }} · {{ currency() }}</span
      >
    </div>
    @if (!hasSales()) {
      <p class="notice">
        {{
          ui.t(
            'No paid sales in this period yet. Your first sale will start the chart.',
            'لسّه ما في مبيعات مدفوعة بهالفترة. أول بيعة رح تبدأ الرسم.'
          )
        }}
      </p>
    }
    <svg
      class="chart"
      viewBox="0 0 720 260"
      role="img"
      [attr.aria-label]="
        ui.t('Daily paid revenue in ', 'الإيراد اليومي المدفوع بعملة ') + currency()
      "
    >
      @for (tick of [0, 1, 2, 3]; track tick) {
        <line
          x1="50"
          x2="710"
          [attr.y1]="220 - tick * 60"
          [attr.y2]="220 - tick * 60"
          stroke="var(--soft-line)"
          stroke-dasharray="3 5"
        />
        <text x="40" [attr.y]="224 - tick * 60" text-anchor="end">
          {{ ((maximum() * tick) / 3).toFixed(0) }}
        </text>
      }
      @for (day of series(); track day.day; let i = $index) {
        <rect
          [attr.x]="54 + i * 22"
          [attr.y]="220 - (day.amount / maximum()) * 180"
          width="15"
          [attr.height]="(day.amount / maximum()) * 180"
          fill="var(--action)"
        >
          <title>{{ day.day }}: {{ ui.money(day.amount, currency()) }}</title>
        </rect>
        @if (i === 0 || i === 14 || i === 29) {
          <text [attr.x]="54 + i * 22" y="248" [attr.text-anchor]="i === 29 ? 'end' : 'start'">
            {{ ui.date(day.day, { day: 'numeric', month: 'short' }) }}
          </text>
        }
      }
    </svg>
    <details>
      <summary>{{ ui.t('View sales as a table', 'اعرض المبيعات بجدول') }}</summary>
      <div class="table-scroll">
        <table class="data-table">
          <caption class="sr-only">
            {{
              ui.t('Daily sales', 'المبيعات اليومية')
            }}
          </caption>
          <thead>
            <tr>
              <th scope="col">{{ ui.t('Date', 'التاريخ') }}</th>
              <th scope="col">{{ ui.t('Paid tickets', 'تذاكر مدفوعة') }}</th>
              <th scope="col">{{ ui.t('Gross revenue', 'إجمالي الإيراد') }}</th>
            </tr>
          </thead>
          <tbody>
            @for (day of series(); track day.day) {
              <tr>
                <td>{{ ui.date(day.day) }}</td>
                <td>{{ day.tickets }}</td>
                <td>{{ ui.money(day.amount, currency()) }}</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    </details>
  `,
  styles: `
    .chart-heading {
      margin-bottom: 24px;
    }
    .chart {
      margin-bottom: 12px;
    }
    summary {
      cursor: pointer;
      padding-block: 12px;
      min-height: 44px;
      font-size: 14px;
    }
    .chart-heading h3 {
      font-size: 28px;
    }
  `,
})
export class SalesChart {
  readonly ui = inject(Appearance);
  readonly sales = input.required<SalesDay[]>();
  readonly currency = input('JOD');
  readonly series = computed(() => {
    const end = new Date();
    return Array.from({ length: 30 }, (_, i) => {
      const date = new Date(
        Date.UTC(end.getUTCFullYear(), end.getUTCMonth(), end.getUTCDate() - 29 + i),
      )
        .toISOString()
        .slice(0, 10);
      const item = this.sales().find(
        (s) => s.day.slice(0, 10) === date && s.currency === this.currency(),
      );
      return { day: date, amount: item?.amount || 0, tickets: item?.tickets || 0 };
    });
  });
  readonly maximum = computed(() => Math.max(1, ...this.series().map((s) => s.amount)));
  readonly hasSales = computed(() => this.series().some((s) => s.tickets > 0));
}
