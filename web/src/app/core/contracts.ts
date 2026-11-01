export interface EventDetails {
  id: string;
  slug: string;
  title: string;
  venue: string;
  startsAt: string;
}
export interface EventPage {
  items: EventDetails[];
  nextCursor: string | null;
}
export interface Seat {
  id: string;
  label: string;
  tier: string;
  amount: number;
  currency: string;
  status: 'Available' | 'Held' | 'Sold';
  holdExpiresAt: string | null;
  revision: string;
}
export interface SeatMap {
  eventId: string;
  seats: Seat[];
}
export interface BookingReceipt {
  orderId: string;
  holdId: string;
  seatId: string;
  expiresAt: string;
  amount: number;
  currency: string;
  status: string;
}
export interface OrderDetails {
  order: BookingReceipt;
  event: EventDetails;
  seatLabel: string;
  tier: string;
}
export interface UserInfo {
  id: string;
  displayName: string;
  role: 'Customer' | 'Organizer';
}
export interface AuthResponse {
  accessToken: string;
  expiresAt: string;
  user: UserInfo;
}
export interface TicketView {
  orderId: string;
  event: EventDetails;
  seatLabel: string;
  tier: string;
  amount: number;
  currency: string;
  ready: boolean;
  qrPayload: string | null;
}
export interface NotificationView {
  orderId: string;
  message: string;
  createdAt: string;
}
export interface TierSales {
  eventId: string;
  tier: string;
  currency: string;
  capacity: number;
  sold: number;
}
export interface RevenueTotal {
  currency: string;
  amount: number;
  tickets: number;
}
export interface SalesDay {
  day: string;
  currency: string;
  amount: number;
  tickets: number;
}
export interface Dashboard {
  events: { event: EventDetails; status: string }[];
  tiers: TierSales[];
  revenue: RevenueTotal[];
  sales: SalesDay[];
}
export interface ExportStatus {
  id: string;
  status: string;
  failure: string | null;
}
export interface EventDraft {
  slug: string;
  title: string;
  venue: string;
  startsAt: string;
  seats: { label: string; tier: string; amount: number; currency: string }[];
}
