import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnDestroy,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Appearance } from '../core/appearance';
import { GateApi } from '../core/gate-api';
import { problem } from '../core/api';
import { AdmissionEntry, EventDetails, GateTicket } from '../generated/models';

@Component({
  selector: 'app-gate',
  imports: [FormsModule, RouterLink],
  templateUrl: './gate.html',
  styleUrl: './gate.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Gate implements OnDestroy {
  readonly ui = inject(Appearance);
  private readonly api = inject(GateApi);
  readonly events = signal<EventDetails[]>([]);
  readonly ticket = signal<GateTicket | null>(null);
  readonly history = signal<AdmissionEntry[]>([]);
  readonly busy = signal(false);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly camera = signal(false);
  readonly cameraPending = signal(false);
  readonly video = viewChild<ElementRef<HTMLVideoElement>>('video');
  eventId = '';
  code = '';
  private inspectedCode = '';
  private key = '';
  private stream?: MediaStream;
  private frame?: ReturnType<typeof setTimeout>;
  private generation = 0;
  private destroyed = false;
  constructor() {
    void this.load();
  }
  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set('');
    try {
      this.events.set(await this.api.events());
    } catch (e) {
      this.error.set(problem(e, this.ui, 'Admission access'));
    } finally {
      this.loading.set(false);
    }
  }
  changeEvent(): void {
    this.stopCamera();
    this.next();
    this.history.set([]);
    void this.refreshHistory();
  }
  next(): void {
    this.ticket.set(null);
    this.code = '';
    this.inspectedCode = '';
    this.key = '';
    this.error.set('');
  }
  async refreshHistory(): Promise<void> {
    const event = this.eventId;
    if (!event) return;
    try {
      const rows = await this.api.history(event);
      if (event === this.eventId) this.history.set(rows);
    } catch (e) {
      if (event === this.eventId) this.error.set(problem(e, this.ui, 'Admission history'));
    }
  }
  invalidate(): void {
    this.stopCamera();
    this.ticket.set(null);
    this.inspectedCode = '';
    this.key = '';
    this.error.set('');
  }
  async inspect(): Promise<void> {
    if (this.busy() || !this.eventId || !this.code.trim()) return;
    this.stopCamera();
    this.busy.set(true);
    this.error.set('');
    this.ticket.set(null);
    this.key = '';
    const code = this.code.trim();
    try {
      this.ticket.set(await this.api.inspect({ eventId: this.eventId, code }));
      this.inspectedCode = code;
      this.key = crypto.randomUUID();
    } catch (e) {
      this.error.set(problem(e, this.ui, 'Ticket inspection'));
    } finally {
      this.busy.set(false);
    }
  }
  async admit(): Promise<void> {
    if (this.busy() || this.ticket()?.status !== 'Ready') return;
    this.busy.set(true);
    this.error.set('');
    try {
      this.ticket.set(
        await this.api.admit({ eventId: this.eventId, code: this.inspectedCode }, this.key),
      );
      await this.refreshHistory();
    } catch (e) {
      this.error.set(
        this.ui.t(
          'Entry is not confirmed. Do not let the group in; retry the same confirmation. ',
          'الدخول غير مؤكّد. لا تسمح للمجموعة بالدخول؛ أعد نفس محاولة التأكيد. ',
        ) + problem(e, this.ui, 'Admission'),
      );
    } finally {
      this.busy.set(false);
    }
  }
  stopCamera(): void {
    this.generation++;
    this.cameraPending.set(false);
    this.camera.set(false);
    if (this.frame) clearTimeout(this.frame);
    this.stream?.getTracks().forEach((t) => t.stop());
    this.stream = undefined;
    const video = this.video()?.nativeElement;
    if (video) video.srcObject = null;
  }
  async startCamera(): Promise<void> {
    this.stopCamera();
    this.error.set('');
    this.next();
    const generation = this.generation;
    this.cameraPending.set(true);
    try {
      if (!navigator.mediaDevices?.getUserMedia) throw new Error('Camera unavailable');
      const stream = await navigator.mediaDevices.getUserMedia({
        video: { facingMode: { ideal: 'environment' }, width: { ideal: 1280 } },
        audio: false,
      });
      if (this.destroyed || generation !== this.generation) {
        stream.getTracks().forEach((t) => t.stop());
        return;
      }
      this.stream = stream;
      this.camera.set(true);
      this.cameraPending.set(false);
      const video = this.video()!.nativeElement;
      video.srcObject = stream;
      await video.play();
      const { default: decode } = await import('jsqr');
      const canvas = document.createElement('canvas');
      const context = canvas.getContext('2d', { willReadFrequently: true })!;
      const scan = () => {
        if (this.destroyed || generation !== this.generation) return;
        if (video.videoWidth > 0) {
          canvas.width = Math.min(video.videoWidth, 960);
          canvas.height = Math.round((video.videoHeight * canvas.width) / video.videoWidth);
          context.drawImage(video, 0, 0, canvas.width, canvas.height);
          const pixels = context.getImageData(0, 0, canvas.width, canvas.height);
          const qr = decode(pixels.data, pixels.width, pixels.height);
          if (qr) {
            this.code = qr.data;
            this.stopCamera();
            void this.inspect();
            return;
          }
        }
        this.frame = setTimeout(scan, 200);
      };
      scan();
    } catch {
      if (generation !== this.generation || this.destroyed) return;
      this.stopCamera();
      this.error.set(
        this.ui.t(
          'Camera unavailable. Allow camera access on HTTPS or localhost, or choose a QR image / paste the code below.',
          'الكاميرا غير متاحة. اسمح بالوصول عبر HTTPS أو localhost، أو اختر صورة QR أو الصق الرمز أدناه.',
        ),
      );
    }
  }
  async image(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file || this.busy()) return;
    this.stopCamera();
    this.next();
    this.busy.set(true);
    try {
      if (
        !['image/png', 'image/jpeg', 'image/webp'].includes(file.type) ||
        file.size > 10 * 1024 * 1024
      )
        throw new Error('Image size/type');
      const bitmap = await createImageBitmap(file);
      const scale = Math.min(1, 1200 / Math.max(bitmap.width, bitmap.height));
      const canvas = document.createElement('canvas');
      canvas.width = Math.round(bitmap.width * scale);
      canvas.height = Math.round(bitmap.height * scale);
      const context = canvas.getContext('2d')!;
      context.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
      bitmap.close();
      const pixels = context.getImageData(0, 0, canvas.width, canvas.height);
      const { default: decode } = await import('jsqr');
      const qr = decode(pixels.data, pixels.width, pixels.height);
      if (!qr || this.destroyed) throw new Error('No QR');
      this.code = qr.data;
    } catch {
      this.error.set(
        this.ui.t(
          'No readable QR. Use a clear PNG/JPEG/WebP image up to 10 MB, or paste the code.',
          'لم نقرأ QR. استخدم صورة واضحة PNG/JPEG/WebP بحجم حتى ١٠ MB، أو الصق الرمز.',
        ),
      );
    } finally {
      this.busy.set(false);
    }
    if (this.code && !this.destroyed) await this.inspect();
  }
  ngOnDestroy(): void {
    this.destroyed = true;
    this.stopCamera();
  }
}
