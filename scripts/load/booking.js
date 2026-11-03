import http from 'k6/http';
import { check } from 'k6';
import exec from 'k6/execution';
import { SharedArray } from 'k6/data';
import { Counter, Rate, Trend } from 'k6/metrics';

const fixture = JSON.parse(open(__ENV.FIXTURE));
const buyers = new SharedArray('signed demo buyers', () => fixture.buyers);
const base = __ENV.BASE_URL || 'http://127.0.0.1:5057';
if (!/^http:\/\/(127\.0\.0\.1|localhost):\d+$/.test(base)) throw new Error('Local development targets only');
const unexpected = new Rate('unexpected_responses');
const wins = new Counter('paid_winners');
const conflicts = new Counter('hold_conflicts');
const flow = new Trend('booking_flow_ms', true);
export const options = {
  scenarios: { booking: { executor: 'shared-iterations', vus: 25, iterations: 500, maxDuration: '3m' } },
  thresholds: {
    checks: ['rate==1'], unexpected_responses: ['rate==0'],
    paid_winners: ['count==100'], hold_conflicts: ['count==400'],
    // A lab regression budget, not a production capacity/SLA claim.
    'http_req_duration{phase:hold}': ['p(95)<5000'],
  },
  systemTags: ['status', 'method', 'name', 'scenario', 'expected_response'],
};
export default function () {
  const buyer = buyers[exec.scenario.iterationInTest];
  const started = Date.now();
  const headers = { Authorization: `Bearer ${buyer.token}`, 'Content-Type': 'application/json' };
  const map = http.get(`${base}/api/v1/events/${fixture.eventId}/seats`, { headers, tags: { name: 'seat-map', phase: 'map' } });
  unexpected.add(map.status !== 200);
  check(map, { 'real 500-seat map': r => r.status === 200 && r.json('seats').length === 500 });
  const hold = http.post(`${base}/api/v1/events/${fixture.eventId}/holds`, JSON.stringify({ seatId: buyer.seatId }), {
    headers: { ...headers, 'Idempotency-Key': buyer.holdKey }, tags: { name: 'hold', phase: 'hold' },
    responseCallback: http.expectedStatuses(201, 409),
  });
  unexpected.add(![201, 409].includes(hold.status));
  check(hold, { 'hold created or legitimate contention': r => [201, 409].includes(r.status) });
  if (hold.status === 409) conflicts.add(1);
  if (hold.status === 201) {
    const order = hold.json('orderId');
    const payment = http.post(`${base}/api/v1/orders/${order}/payment`, null, {
      headers: { ...headers, 'Idempotency-Key': buyer.payKey }, tags: { name: 'payment', phase: 'payment' },
    });
    const paid = payment.status === 200 && payment.json('status') === 'Paid';
    unexpected.add(!paid);
    check(payment, { 'winning customer paid': () => paid });
    if (paid) wins.add(1);
  }
  flow.add(Date.now() - started);
}
export function handleSummary(data) {
  return { [__ENV.SUMMARY || 'summary.json']: JSON.stringify(data, null, 2) };
}
