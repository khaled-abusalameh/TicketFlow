import { mergeSeat } from './seat-store';
import { Seat } from './contracts';
import { seatRows } from '../shared/seat-map';
import { safeReturnUrl } from './auth-guard';
const seat: Seat = {
  id: 'seat',
  label: 'A2',
  tier: 'Stalls',
  amount: 35,
  currency: 'JOD',
  status: 'Available',
  holdExpiresAt: null,
  revision: '0000000000000002',
};
describe('Seat snapshot reconciliation', () => {
  it('ignores delayed broadcasts with an older SQL rowversion', () => {
    expect(
      mergeSeat({ ...seat, status: 'Held' }, { ...seat, revision: '0000000000000001' }).status,
    ).toBe('Held');
  });
  it('accepts a newer authoritative refund snapshot', () => {
    expect(
      mergeSeat({ ...seat, status: 'Sold' }, { ...seat, revision: '0000000000000003' }).status,
    ).toBe('Available');
    expect(mergeSeat({ ...seat, status: 'Sold' }, seat).status).toBe('Sold');
  });
  it('accepts equal-version expiry refreshes without changing seat identity', () => {
    expect(mergeSeat({ ...seat, status: 'Held' }, seat).status).toBe('Available');
    expect(mergeSeat(seat, { ...seat, id: 'another' })).toBe(seat);
  });
  it('orders physical rows and seat numbers consistently, independent of language', () => {
    const rows = seatRows([
      { ...seat, label: 'B1' },
      { ...seat, label: 'A10' },
      { ...seat, label: 'A2' },
    ]);
    expect(rows.map((r) => r.name)).toEqual(['A', 'B']);
    expect(rows[0].seats.map((s) => s.label)).toEqual(['A2', 'A10']);
  });
});
describe('Authentication return destinations', () => {
  it('preserves an event seat selection', () =>
    expect(safeReturnUrl('/events/event-1?seat=seat-1')).toBe('/events/event-1?seat=seat-1'));
  it('preserves a group selection', () =>
    expect(safeReturnUrl('/events/event-1?seats=seat-1,seat-2')).toBe(
      '/events/event-1?seats=seat-1,seat-2',
    ));
  it.each([
    '//outside.test',
    'https://outside.test',
    '/\\outside.test',
    '/tickets?next=https://outside.test',
  ])('rejects external or unexpected destination %s', (value) =>
    expect(safeReturnUrl(value)).toBe('/tickets'),
  );
});
