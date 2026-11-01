import { ServerClock } from './server-clock';

describe('ServerClock', () => {
  it('corrects client clock skew using the request midpoint', () => {
    const clock = new ServerClock();
    clock.synchronize(
      '2026-11-01T18:00:00Z',
      Date.parse('2026-11-01T17:55:00Z'),
      Date.parse('2026-11-01T17:55:02Z'),
    );
    expect(clock.remainingSeconds('2026-11-01T18:10:00Z', Date.parse('2026-11-01T17:55:01Z'))).toBe(
      600,
    );
  });
  it('never displays a negative countdown', () => {
    expect(
      new ServerClock().remainingSeconds(
        '2026-11-01T18:00:00Z',
        Date.parse('2026-11-01T18:01:00Z'),
      ),
    ).toBe(0);
  });
  it('rejects a reversed round trip', () => {
    expect(() => new ServerClock().synchronize('2026-11-01T18:00:00Z', 2, 1)).toThrow();
  });
});
