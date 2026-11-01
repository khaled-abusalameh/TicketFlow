import { DOCUMENT } from '@angular/common';
import { afterNextRender, effect, inject, Injectable, signal } from '@angular/core';
@Injectable({ providedIn: 'root' })
export class Appearance {
  private readonly document = inject(DOCUMENT);
  readonly language = signal<'en' | 'ar'>('en');
  readonly theme = signal<'light' | 'dark'>('light');
  constructor() {
    afterNextRender(() => {
      try {
        this.language.set(localStorage.getItem('tf-language') === 'ar' ? 'ar' : 'en');
        this.theme.set(localStorage.getItem('tf-theme') === 'dark' ? 'dark' : 'light');
      } catch {
        /* Optional preferences. */
      }
    });
    effect(() => {
      this.document.documentElement.setAttribute('lang', this.language());
      this.document.documentElement.setAttribute('dir', this.language() === 'ar' ? 'rtl' : 'ltr');
      this.document.documentElement.setAttribute('data-theme', this.theme());
    });
  }
  t(en: string, ar: string): string {
    return this.language() === 'ar' ? ar : en;
  }
  toggleLanguage(): void {
    this.language.update((v) => (v === 'en' ? 'ar' : 'en'));
    this.save();
  }
  toggleTheme(): void {
    this.theme.update((v) => (v === 'light' ? 'dark' : 'light'));
    this.save();
  }
  money(amount: number, currency = 'JOD'): string {
    return new Intl.NumberFormat(this.language() === 'ar' ? 'ar-JO' : 'en-JO', {
      style: 'currency',
      currency,
    }).format(amount);
  }
  date(
    value: string,
    options: Intl.DateTimeFormatOptions = { day: 'numeric', month: 'short', year: 'numeric' },
  ): string {
    return new Intl.DateTimeFormat(this.language() === 'ar' ? 'ar-JO' : 'en-GB', {
      ...options,
      timeZone: 'Asia/Amman',
    }).format(new Date(value));
  }
  private save(): void {
    try {
      localStorage.setItem('tf-language', this.language());
      localStorage.setItem('tf-theme', this.theme());
    } catch {
      /* In-memory choices still work. */
    }
  }
}
