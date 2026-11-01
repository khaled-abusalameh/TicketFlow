import { ChangeDetectionStrategy, Component, input } from '@angular/core';
@Component({
  selector: 'app-poster',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: ` <div
    class="poster"
    [class.sand]="tone() === 1"
    [class.red]="tone() === 2"
    aria-hidden="true"
  >
    <span class="edition">TF / LIVE SESSIONS</span>
    <svg viewBox="0 0 640 440" preserveAspectRatio="xMidYMid slice">
      <g fill="none" stroke="currentColor" stroke-width="2">
        @for (radius of rings; track radius) {
          <circle cx="320" cy="220" [attr.r]="radius" />
        }
        <path d="M0 220h640M320 0v440" opacity=".4" />
      </g>
      <path d="M320 30a190 190 0 0 1 0 380Z" fill="currentColor" />
      <circle cx="320" cy="220" r="34" class="disc" />
    </svg>
    <div class="poster-type">
      <span class="poster-kicker">{{ kicker() }}</span
      ><strong>{{ title() }}</strong
      ><span class="poster-bottom">ONE NIGHT. BE THERE. <span>↗</span></span>
    </div>
  </div>`,
  styles: `
    :host {
      display: block;
      height: 100%;
    }
    .poster {
      min-height: 420px;
      height: 100%;
      background: var(--poster);
      color: var(--poster-accent);
      position: relative;
      overflow: hidden;
      padding: 28px;
    }
    .poster svg {
      position: absolute;
      inset: 0;
      width: 100%;
      height: 100%;
      opacity: 0.43;
    }
    .edition {
      position: relative;
      font-size: 11px;
      letter-spacing: 0.2em;
    }
    .poster-type {
      position: relative;
      display: flex;
      flex-direction: column;
      justify-content: end;
      min-height: 370px;
    }
    .poster-type strong {
      font:
        800 clamp(48px, 7vw, 96px)/0.9 Barlow,
        Arial,
        sans-serif;
      max-width: 8ch;
      text-transform: uppercase;
      letter-spacing: -0.02em;
      overflow-wrap: anywhere;
    }
    .poster-kicker {
      font-size: 12px;
      letter-spacing: 0.16em;
      margin-bottom: 16px;
    }
    .poster-bottom {
      display: flex;
      justify-content: space-between;
      font-size: 10px;
      letter-spacing: 0.2em;
      margin-top: 24px;
      padding-top: 16px;
      border-top: 1px solid currentColor;
    }
    .poster-bottom span {
      font-size: 24px;
      line-height: 1;
    }
    .disc {
      fill: var(--poster);
    }
    .sand {
      background: var(--gold);
      color: var(--on-gold);
    }
    .sand .disc {
      fill: var(--gold);
    }
    .red {
      background: var(--action);
      color: var(--on-action);
    }
    .red .disc {
      fill: var(--action);
    }
    @media (max-width: 600px) {
      .poster {
        min-height: 350px;
        padding: 24px;
      }
      .poster-type {
        min-height: 300px;
      }
      .poster-type strong {
        font-size: 68px;
      }
    }
  `,
})
export class Poster {
  readonly title = input('AMMAN AFTER HOURS');
  readonly kicker = input('THE LIVE EDIT');
  readonly tone = input(0);
  readonly rings = [50, 70, 90, 110, 130, 150, 170, 190, 210, 230, 250, 270, 290];
}
