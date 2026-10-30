import { Injectable } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class ServerClock {
  private offsetMilliseconds = 0;

  synchronize(serverUtc: string, requestStarted: number, responseReceived: number): void {
    const server = Date.parse(serverUtc);
    if (!Number.isFinite(server) || responseReceived < requestStarted) {
      throw new Error('Invalid server clock sample');
    }
    // Midpoint compensates for round-trip latency; expiry is still enforced by the server.
    this.offsetMilliseconds = server - (requestStarted + responseReceived) / 2;
  }

  remainingSeconds(expiresAt: string, localNow: number): number {
    const expiry = Date.parse(expiresAt);
    if (!Number.isFinite(expiry)) return 0;
    return Math.max(0, Math.ceil((expiry - localNow - this.offsetMilliseconds) / 1000));
  }
}
