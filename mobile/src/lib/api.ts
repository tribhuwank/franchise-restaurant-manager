import { Platform } from 'react-native';
import { restaurantHeader } from './restaurant';
// Thin client for the Franchise API. Set EXPO_PUBLIC_API_URL to the API's address
// (for a phone on the same Wi-Fi, use your computer's LAN IP, not localhost).
export const API_URL = process.env.EXPO_PUBLIC_API_URL ?? 'http://localhost:5080';

export type Outlet = {
  id: number; name: string; city: string; countryCode: 'NP' | 'IN'; currency: 'NPR' | 'INR';
  dailyTarget: number; paymentMethods: string[];
  /** It has rooms for guests: show the hotel screen and "Room" as a way to pay. */
  hotel?: boolean;
  /** It has no restaurant: hide the restaurant screens. */
  hotelOnly?: boolean;
  /** What isn't in the restaurant's package (the server's Hosting/Parts.cs): the app hides it. */
  off?: string[];
};
export type MenuItem = { id: number; name: string; category: string; price: number; currency: string; available: boolean; photoUrl?: string | null };
/** Where tills find the kitchen tablet on the outlet's Wi-Fi, and the key they sign local tickets with. */
export type KitchenLinkInfo = { address: string | null; updatedAt: string | null; key: string };
export type OrderType = 'DineIn' | 'Takeaway' | 'Delivery';
export type OrderStatus = 'AwaitingPayment' | 'New' | 'Preparing' | 'Ready' | 'Served' | 'Cancelled';
export type Order = {
  id: number; outletId: number; number: number; type: OrderType; status: OrderStatus; paymentMethod: string;
  currency: string; subtotal: number; tax: number; total: number; createdAt: string; clientOrderId: string | null;
  payment: Payment | null;
  lines: { menuItemId: number; name: string; quantity: number; unitPrice: number }[];
  /** Normal: a counter order. TabRound: a round for a table, paid on its bill. TabBill: a table's bill. */
  kind: 'Normal' | 'TabRound' | 'TabBill'; tabId: number | null; tableName: string | null;
  discount: number; discountLabel: string | null; customerId: number | null; pointsRedeemed: number; pointsEarned: number;
  /** Delivery app the order came through, and that app's order number. */
  channel: string | null; channelOrderId: string | null; commission: number; taxPaidByPlatform: boolean;
  /** Our own delivery: the delivery charge, included in subtotal, tax and total. */
  deliveryFee: number;
  /** Placed by the customer on the website, and who placed it. */
  online: boolean; contactName: string | null; contactPhone: string | null;
};
export type Channel = { id: number; code: string; name: string; countryCode: string; commissionRate: number; collectsTax: boolean };
export type Discount = {
  id: number; name: string; kind: 'Percent' | 'Amount'; value: number; countryCode: string | null;
  minSpend: number; maxAmount: number; managerOnly: boolean; active: boolean; validFrom: string | null; validTo: string | null;
};
export type Customer = { id: number; countryCode: string; phone: string; name: string | null; points: number; visits: number; pointsValue: number; canRedeem: boolean; marketingOptIn?: boolean;
  /** The country's loyalty rules from head office's Settings page. */
  earnPer?: number; pointValue?: number; minRedeem?: number };
/** Offer and loyalty fields sent with an order or a table bill. */
export type KitchenLine = { id: number; ingredientId: number; item: string; unit: string; quantity: number; receivedQuantity: number | null; batchCode: string | null; useBy: string | null; unitCost: number };
export type KitchenDelivery = { id: number; kitchen: string; status: 'Sent' | 'Received' | 'Cancelled'; currency: string; value: number; sentAt: string; receivedAt: string | null; note: string | null; lines: KitchenLine[] };
export type KitchenDeliveries = { deliveries: KitchenDelivery[]; useSoon: KitchenLine[]; hasKitchen: boolean };
export type WalletEntry = { kind: 'TopUp' | 'Spent' | 'Refund' | 'Cashback' | 'Adjustment'; amount: number; balanceAfter: number; outlet: string | null; orderNumber: number | null; method: string | null; note: string | null; at: string };
export type Wallet = { customerId: number; phone: string; name: string | null; currency: string; balance: number; maxBalance: number; texted: boolean; entries: WalletEntry[] };
export type GiftCard = { id: number; code: string; currency: string; value: number; balance: number; status: string; soldAt: string; recipientName: string | null;
  expiresOn: string | null; texted: boolean; slip: string; entries: { kind: string; amount: number; outlet: string; orderNumber: number | null; at: string }[] };
export type OfferFields = { discountId?: number; customerPhone?: string; customerName?: string; redeemPoints?: number };
/** Loyalty defaults, used only when a member's record doesn't carry head office's rules. */
export const POINT_VALUE = 1;
export const MIN_REDEEM = 100;
export const pointValue = (m: Customer | null | undefined) => m?.pointValue ?? POINT_VALUE;
export const minRedeem = (m: Customer | null | undefined) => m?.minRedeem ?? MIN_REDEEM;
/** Mirrors the API: what an offer takes off a menu total, or null if the bill is too small. */
export function offerAmount(d: Discount, menuSum: number): number | null {
  if (menuSum < d.minSpend) return null;
  let off = d.kind === 'Percent' ? Math.round(menuSum * d.value) / 100 : d.value;
  if (d.kind === 'Percent' && d.maxAmount > 0) off = Math.min(off, d.maxAmount);
  return Math.min(off, menuSum);
}
export type Booking = { id: number; code: string; name: string; phone: string; partySize: number; at: string; minutes: number; tableId: number | null;
  table: string | null; note: string | null; status: 'Booked' | 'Seated' | 'Cancelled' | 'NoShow'; source: string; reminded: boolean; link: string };
export type WaitEntry = { id: number; code: string; name: string; phone: string | null; partySize: number; quoteMinutes: number; status: 'Waiting' | 'Notified' | 'Seated' | 'Left';
  addedAt: string; notifiedAt: string | null; position: number; link: string };
export type BookingSettings = { bookings: boolean; hours: string; maxParty: number; sms: boolean };
export type BookingDay = { date: string; bookings: Booking[]; waiting: WaitEntry[]; settings: BookingSettings };
export type AccountsPnl = { currency: string; from: string; totalIncome: number; totalExpenses: number; profit: number; foodCostShare: number | null; labourShare: number | null };
export type OutletInsight = { outletId: number; currency: string; forecast: { date: string; weekday: string; sales: number | null; low: number | null; high: number | null; weeks: number }[];
  nextWeekInr: number | null; prepFor: string; prep: { menuItemId: number; name: string; quantity: number }[]; worstDish?: string | null };
export type OpsItem = { index: number; text: string; photo: boolean; critical: boolean; ok: boolean | null; note: string | null; photoUrl: string | null; by: string | null };
export type OpsRun = { id: number; templateId: number; name: string; kind: string; date: string; completedAt: string | null; score: number | null; criticalFails: number;
  answered: number; total: number; items: OpsItem[] };
export type OpsSummary = { id: number; templateId: number; name: string; kind: string; date: string; completedAt: string | null; score: number | null; criticalFails: number; answered: number; total: number };
export type OpsAction = { id: number; text: string; note: string | null; critical: boolean; due: string; overdue: boolean; status: string; donePhotoUrl: string | null };
export type OutletOps = { date: string; daily: { template: { id: number; name: string }; run: OpsSummary | null }[]; audits: OpsSummary[]; onboarding: OpsSummary | null; actions: OpsAction[] };
export type MyCourse = { id: number; title: string; summary: string | null; required: boolean; lessons: number; questions: number; passPercent: number;
  status: 'NotStarted' | 'Failed' | 'Done' | 'DueSoon' | 'Expired'; passedAt: string | null; validUntil: string | null; lastScore: number | null };
export type CourseToTake = { id: number; title: string; summary: string | null; passPercent: number; lessons: { title: string; text: string; videoUrl: string | null }[];
  quiz: { index: number; text: string; options: string[] }[]; status: MyCourse };
export type QuizResult = { score: number; passed: boolean; passPercent: number; wrong: number[]; correct: number[] | null; status: MyCourse };
export type TeamTraining = { outletId: number; people: number; requiredDone: number; requiredTotal: number; expired: number; courses: { id: number; title: string; required: boolean }[];
  peopleRows: { userId: number; name: string; role: string; requiredDone: number; requiredTotal: number; courses: { courseId: number; status: string; validUntil: string | null }[] }[] };
export type EquipmentItem = { id: number; name: string; kind: string; status: 'Working' | 'Broken' | 'Retired'; nextServiceDue: string | null; daysToService: number | null;
  inWarranty: boolean; serviceContact: string | null; openJobId: number | null };
export type EquipmentJob = { id: number; equipmentId: number; equipment: string; kind: string; description: string; urgent: boolean; status: string; reportedAt: string;
  reportedBy: string | null; fixedAt: string | null; fixNote: string | null; cost: number | null; currency: string; hoursDown: number };
export type ComplaintNote = { id: number; public: boolean; fromCustomer: boolean; author: string | null; text: string; at: string };
export type Complaint = { id: number; code: string; outletId: number; orderNumber: number | null; name: string; phone: string | null; channel: string; category: string;
  details: string; urgent: boolean; status: string; assignedTo: string | null; createdAt: string; dueAt: string; overdue: boolean; hoursOpen: number;
  resolution: string | null; remedy: string | null; remedyAmount: number | null; currency: string; satisfied: boolean | null; reopened: number; notes: ComplaintNote[] };
export type OutletComplaints = { open: Complaint[]; recent: Complaint[]; overdue: number; categories: string[]; remedies: string[]; maxGoodwill: number; currency: string };
export type SwapRow = { id: number; rotaShiftId: number; date: string; start: string; end: string; hours: number; role: string; from: string; takenBy: string | null;
  status: string; note: string | null; mine: boolean; canTake: boolean };
export type MyShift = { id: number; date: string; start: string; end: string; hours: number; swapId: number | null; swapStatus: string | null };
export type MySwaps = { staffId: number | null; name: string | null; shifts: MyShift[]; open: SwapRow[]; mine: SwapRow[] };
export type TempUnit = { id: number; name: string; kind: string; minC: number; maxC: number; device: boolean; active: boolean;
  last: { at: string; celsius: number; outOfRange: boolean } | null; status: string; checksToday: number };
export type OutletTemps = { sensors: TempUnit[]; inAlarm: number; due: number; logEveryHours: number };
export type OutletEquipment = { items: EquipmentItem[]; open: EquipmentJob[]; recent: EquipmentJob[]; broken: number; serviceDue: number; spendThisMonth: number; currency: string };
export type CateringPrep = { events: { id: number; customerName: string; eventDate: string; eventTime: string | null; guests: number; delivery: boolean;
  lines: { menuItemId: number; name: string; quantity: number }[] }[]; ingredients: { ingredientId: number; name: string; unit: string; quantity: number }[] };
export type Photo = { uri: string; mimeType?: string | null; fileName?: string | null };
export type TableInfo = {
  id: number; name: string; seats: number; area: string | null; sortOrder: number; active: boolean;
  tab: { id: number; covers: number; openedAt: string; rounds: number; total: number; billing: boolean } | null;
  /** A guest at this table asked from its QR code: 'waiter' or 'bill'. */
  call?: string | null; callAt?: string | null;
};
export type TabLine = { menuItemId: number; name: string; quantity: number; unitPrice: number };
export type Tab = {
  id: number; outletId: number; tableId: number; tableName: string; covers: number; status: 'Open' | 'Closed' | 'Cancelled';
  openedAt: string; closedAt: string | null; currency: string; rounds: Order[]; remaining: TabLine[]; remainingTotal: number; bills: Order[];
};
/** A regular customer who pays later, up to a limit. */
/** Hotel: a stay in lists, in full, and the front desk's day. */
export type StayRow = { id: number; status: 'Booked' | 'InHouse' | 'CheckedOut' | 'Cancelled' | 'NoShow'; guestName: string; phone: string | null; roomId: number | null; roomName: string | null; typeId: number; typeName: string;
  arrive: string; depart: string; nights: number; adults: number; children: number; source: string; meals: string; rate: number; currency: string; note: string | null; total: number; paid: number; due: number;
  /** A bill for services only, without a room. */ visit?: boolean };
export type HotelRoom = { id: number; name: string; typeId: number; typeName: string; state: 'Clean' | 'Dirty' | 'OutOfOrder'; stateNote: string | null; active: boolean; stay: StayRow | null; nextArrive: string | null };
export type HotelBoard = { settings: { on: boolean; checkIn: string; checkOut: string; consent: boolean }; today: string; currency: string; types: { id: number; name: string; sleeps: number; rate: number; active: boolean }[];
  rooms: HotelRoom[]; arrivals: StayRow[]; leaving: StayRow[]; inHouse: number; guests: number; free: number; toClean: number; fnmisWaiting: number; paymentMethods: string[]; requests?: number };
/** Trips, halls and services the hotel books, and one booking or request from the website (for a service, or for a room when serviceId is null). */
export type HotelService = { id: number; name: string; price: number; per: 'Person' | 'Booking' | 'Hour'; capacity: number | null; times: string[]; active: boolean; partner: string | null };
export type ServiceBooking = { id: number; status: 'Requested' | 'Confirmed' | 'Done' | 'Declined' | 'Cancelled' | 'NoShow'; serviceId: number | null; what: string; date: string; time: string; endDate: string; endTime: string;
  nights: number | null; name: string; phone: string | null; people: number; children: number; amount: number; currency: string; note: string | null; reason: string | null; stayId: number | null; due: number | null; partner: string | null };
export type HotelDiary = { today: string; currency: string; requests: ServiceBooking[]; bookings: ServiceBooking[]; services: HotelService[] };
export type Vacancy = { typeId: number; name: string; sleeps: number; rate: number; free: number; roomIds: number[] };
export type StayGuest = { id: number; name: string; nationality: string; birthDate: string | null; minor: boolean; idType: string; idNumber: string; phone: string | null; address: string | null; guardianName: string | null;
  fnmisAt: string | null; erased: boolean };
export type StayVisitor = { id: number; name: string; phone: string; arrivedAt: string; leftAt: string | null };
export type StayLine = { id: number | null; kind: string; text: string; quantity: number; amount: number; voided: boolean };
export type Stay = { stay: StayRow; guests: StayGuest[]; visitors: StayVisitor[]; missing: string[]; lines: StayLine[]; nightsToday: number; totalToday: number; billOrderId: number | null; billNumber: number | null;
  invoiceNumber: string | null; taxReady: boolean; text: string };
export type StayMoney = { amount: number; method: string; reference?: string | null };
export type InHouseRoom = { stayId: number; room: string; guestName: string; meals: string };
export type Khata = { id: number; name: string; phone: string; balance: number; limit: number; available: number; active: boolean };
/** Paid to the outlet's own QR (with the transaction number), or put on a khata. */
export type ExtraPay = { paymentReference?: string; creditAccountId?: number; stayId?: number };
export type BillRequest = OfferFields & ExtraPay & { paymentMethod: string; lines?: { menuItemId: number; quantity: number }[] };
export type Payment = {
  id: number; method: string; amount: number; currency: string; status: 'Pending' | 'Paid' | 'Failed' | 'Cancelled';
  checkoutUrl: string | null; qrImageUrl: string | null; transactionId: string | null; error: string | null;
};
/** Paid at the counter. Everything else (UPI, eSewa, Khalti, Fonepay) needs a connection to confirm. */
export const IMMEDIATE = ['Cash', 'Card'];
export type NewOrder = OfferFields & ExtraPay & {
  channel?: string; channelOrderId?: string;
  /** Our own delivery: the area, the address and directions for the rider. The phone goes in customerPhone. */
  deliveryZoneId?: number; deliveryAddress?: string; deliveryNote?: string;
  type: OrderType; paymentMethod: string; lines: { menuItemId: number; quantity: number }[];
  /** Made up on the device so a resend can't create a second order. */
  clientOrderId: string;
  placedAt: string;
  /** A round for this table's tab; payment method "Tab". */
  tabId?: number;
};
export type Receipt = { orderNumber: number; total: number; currency: string; text: string };
export type Invoice = {
  id: number; orderId: number; orderNumber: number; kind: 'TaxInvoice' | 'AbbreviatedTaxInvoice'; status: 'Issued' | 'Cancelled';
  title: string; number: string; fiscalYear: string; localDate: string; buyerName: string | null; buyerTaxId: string | null;
  total: number; currency: string; printCount: number; text: string;
  /** What the QR code printed under a Nepal invoice says. */
  qr: string | null;
};
export type Refund = {
  id: number; orderId: number; method: string; amount: number; currency: string; status: 'Pending' | 'Processed' | 'Failed';
  reason: string; byProvider: boolean; instruction: string; error: string | null; createdAt: string;
  creditNoteNumber: string | null; text: string;
  /** Staff still have to say they sent or handed over the money. */
  needsConfirm?: boolean;
};
/** Money a manager still has to send back: no refund entered yet (or it failed), or one nobody has confirmed as sent. */
export type RefundDue = {
  orderId: number; number: number; name: string | null; phone: string | null; todo: 'Refund' | 'Confirm'; why: 'Cancelled' | 'NotDelivered' | 'Refund'; refundId: number | null;
  method: string; amount: number; currency: string; daysLeft: number; overdue: boolean; error: string | null;
};
export type RefundSummary = { paid: number; refunded: number; left: number; currency: string; refunds: Refund[] };
export type SalesSummary = {
  from: string; to: string; netChange: number | null;
  totals: { netInr: number; orders: number; averageTicketInr: number; refundsInr: number };
  periods: { start: string; label: string; netInr: number; orders: number; outlets: { outletId: number; net: number; orders: number }[] }[];
  outlets: { outletId: number; currency: string; net: number; orders: number; averageTicket: number; refunds: number; ofTarget: number }[];
  topItems: { name: string; quantity: number }[];
  hours: { hour: number; orders: number }[];
};
export type Attendance = { status: 'Upcoming' | 'OnShift' | 'OnTime' | 'Late' | 'NotIn' | 'NoShow'; clockIn: string | null; lateMinutes: number | null; workedHours: number | null };
export type RotaShift = { id: number; staffId: number; staffName: string; date: string; start: string; end: string; breakMinutes: number; hours: number;
  note: string | null; published: boolean; attendance: Attendance };
export type Rota = {
  weekStart: string; weekEnd: string; currency: string; shifts: RotaShift[];
  staff: { id: number; name: string; role: string; hours: number; cost: number | null; warnings: string[] }[];
  hours: number; labourCost: number | null; lastWeekSales: number | null; labourShare: number | null; unpublished: number; warnings: string[];
};
export type ShiftInput = { staffId: number; date: string; start: string; end: string; breakMinutes: number; note?: string };
export type BuyerDetails = { buyerName?: string; buyerAddress?: string; buyerTaxId?: string; buyerState?: string; full?: boolean };
export type Stock = { ingredientId: number; name: string; unit: string; quantity: number; parLevel: number; low: boolean; onOrder: number; reorderAt: number; drafted: number; counted?: boolean };
export type DraftLine = { id: number; ingredientId: number; ingredient: string; unit: string; quantity: number; stock: number; reorderAt: number; parLevel: number;
  unitPrice: number | null; cost: number | null };
export type DraftGroup = { supplierId: number | null; supplier: string; phone: string | null; leadDays: number; total: number; lines: DraftLine[]; message: string };
export type Reorder = { autoReorder: boolean; currency: string; groups: DraftGroup[]; drafts: number };
export type PurchaseOrder = { id: number; ingredientId: number; ingredient: string; quantity: number; status: 'Ordered' | 'Received' | 'Draft';
  supplierId: number | null; supplier: string; unitPrice: number | null; cost: number | null };
export type Supplier = { id: number; name: string; currency: string; phone: string | null; leadDays: number;
  prices: { ingredientId: number; ingredient: string; unit: string; unitPrice: number }[] };
export const WASTE_REASONS = ['Expired', 'Spoiled', 'Dropped', 'Overproduced', 'Returned', 'Other'] as const;
export type WasteReason = typeof WASTE_REASONS[number];
export type WasteEntry = { id: number; ingredientId: number; ingredient: string; unit: string; quantity: number; reason: WasteReason; note: string | null;
  cost: number | null; currency: string; loggedBy: string; at: string; undone: boolean };
/** Why a manager corrected a count. Opening and Delivery only add stock the app didn't know about. */
export const COUNT_REASONS = { Opening: 'First count', Routine: 'Regular count', Delivery: 'Delivery not entered', Missing: 'Stolen or missing', Other: 'Other' } as const;
export type CountReason = keyof typeof COUNT_REASONS;
export type StockCount = { id: number; ingredientId: number; ingredient: string; unit: string; oldQuantity: number; newQuantity: number; difference: number; reason: CountReason;
  note: string | null; cost: number | null; currency: string; countedBy: string; at: string; undone: boolean };
export type StockCountList = { currency: string; missing: number; found: number; unpriced: number; entries: StockCount[] };
export type WasteList = { currency: string; cost: number; unpricedEntries: number; entries: WasteEntry[] };
export type Staff = { id: number; name: string; role: string; hourlyRate: number; currency: string; clockedIn: boolean; since: string | null;
  monthlySalary: number | null; inContributions: boolean; userId: number | null;
  /** First and last day at work (2027-01-15). Older servers don't send them. */
  joinedOn?: string | null; leftOn?: string | null };
export type StaffEdit = { name: string; role: string; hourlyRate: number; monthlySalary: number | null; inContributions: boolean; userId: number | null };
export type MyClock = { linked: boolean; name: string | null; outlet: string | null; clockedIn: boolean; since: string | null; radiusM: number;
  outletOnMap: boolean; today: RotaShift | null; weekHours: number };
export type ClockRecord = { id: number; clockIn: string; clockOut: string | null; hours: number | null; source: 'manager' | 'phone' | 'fixed'; located: boolean; editNote: string | null };
export type Contribution = { name: string; employeePct: number; employerPct: number; wageCap: number | null; onlyUpTo: number | null };
export type PayrollTerms = { dayHours: number; weekHours: number; overtimeRate: number; salaryHours: number; contributions: Contribution[] };
export type PayrollSettings = { terms: PayrollTerms; clockRadiusM: number; currency: string; default: boolean };
export type PayLine = { id: number; staffId: number; name: string; role: string; hourlyRate: number; monthlySalary: number | null; daysWorked: number;
  regularHours: number; overtimeHours: number; regularPay: number; overtimePay: number; bonus: number; advance: number; note: string | null; gross: number;
  contributions: { name: string; employee: number; employer: number }[]; employeeContributions: number; employerContributions: number; net: number;
  openClocks: number; paidAt: string | null; paidMethod: string | null };
export type PayRun = { id: number; outletId: number; outlet: string; month: string; status: 'Draft' | 'Final'; currency: string; terms: PayrollTerms;
  createdAt: string; finalizedAt: string | null; lines: PayLine[]; gross: number; net: number; employerContributions: number; employerCost: number;
  unpaid: number; warnings: string[] };
export type PayRunSummary = { id: number; month: string; status: 'Draft' | 'Final'; currency: string; people: number; net: number; employerCost: number; unpaid: number };
export type Payslip = { id: number; outlet: string; month: string; currency: string; line: PayLine };
export const PAY_METHODS = ['Cash', 'Bank', 'eSewa', 'Khalti', 'UPI', 'Cheque'] as const;

export type Role = 'Owner' | 'HeadOffice' | 'Manager' | 'Cashier' | 'Cook' | 'Rider' | 'FrontDesk' | 'TableManager';
export type Zone = { id: number; name: string; fee: number; minOrder: number; minutes: number; active: boolean; sortOrder: number;
  /** Drawn on the head office website; the phone keeps it as it is. */
  shape?: [number, number][] | null; maxKm?: number | null; feePerKm?: number };
export type DeliveryStatus = 'Waiting' | 'Assigned' | 'OnTheWay' | 'Delivered' | 'Failed';
export type Delivery = {
  id: number; orderId: number; orderNumber: number; orderStatus: OrderStatus; items: string; total: number; currency: string; paymentMethod: string;
  zone: string | null; customerName: string | null; phone: string; address: string; note: string | null; status: DeliveryStatus;
  riderId: number | null; riderName: string | null; cashToCollect: number; cashCollected: number | null; cashHandedIn: boolean; promisedMinutes: number;
  createdAt: string; assignedAt: string | null; pickedUpAt: string | null; finishedAt: string | null; failReason: string | null;
  /** The code in the customer's tracking link. */
  trackingCode: string | null;
  /** The drop-off point, when the customer shared their location. */
  latitude: number | null; longitude: number | null;
  /** Given out by automatic assignment; the rider may hand it back. */
  autoAssigned: boolean;
  /** The customer's tip (all the rider's), and the rider's pay, set when the job finishes. */
  tip: number; riderPay: number; km: number | null;
  /** How close in metres the rider must be to mark it delivered without a reason; 0 or missing when the server doesn't check. */
  deliverWithin?: number;
  /** How far away the rider was, and their reason, when they marked it delivered somewhere else. */
  awayMeters?: number | null; awayReason?: string | null;
};
export type SmsGateway = { enabled: boolean; url: string | null; user: string | null; hasPassword: boolean };
export type AlertLog = { at: string; channel: 'push' | 'web' | 'sms'; to: string; text: string; sent: boolean; error: string | null; orderId: number | null };
export type PayTerms = { basePay: number; perKm: number; currency: string; default: boolean };
export type RiderOwed = { riderId: number; name: string; deliveries: number; km: number; pay: number; tips: number; total: number; cashHeld: number;
  todayDeliveries: number; todayTotal: number };
export type Payout = { id: number; riderId: number; riderName: string; deliveries: number; km: number; pay: number; tips: number; total: number; currency: string;
  method: string; note: string | null; paidAt: string };
export type PaySheet = { terms: PayTerms; riders: RiderOwed[]; unpaid: { jobId: number; orderNumber: number; status: string; finishedAt: string | null; km: number | null; pay: number; tip: number }[]; payouts: Payout[] };
export type Rider = { userId: number; name: string; active: number; deliveredToday: number; cashHeld: number;
  /** Last position the rider's phone shared, and when. */
  latitude: number | null; longitude: number | null; seenAt: string | null; onDuty: boolean; stars: number | null };
export type User = { id: number; username: string; displayName: string; role: Role; outletId: number | null; active: boolean; mustChangePassword: boolean; phone: string | null };
/** The customer ordering website, for tracking links. Set EXPO_PUBLIC_SHOP_URL in production. */
export const SHOP_URL = (process.env.EXPO_PUBLIC_SHOP_URL ?? 'http://localhost:3000').replace(/\/$/, '');
let site: string | null = null;
/** Another restaurant's own website address, from its theme. Null for the business the app was built for. */
export const setSite = (url: string | null) => { site = url; };
export const trackingLink = (code: string) => `${site ?? SHOP_URL}/track/${code}`;
export type LoginResponse = { token: string; expiresAt: string; user: User };

let token: string | null = null;
let onUnauthorized: (() => void) | null = null;
/** Called by the session on sign-in and sign-out. */
export function setAuth(t: string | null, onExpired: (() => void) | null) { token = t; onUnauthorized = onExpired; }
export const getToken = () => token;

/** The server answered with an error. Anything else thrown by fetch means the server couldn't be reached. */
export class ApiError extends Error {
  /** `need` says what's missing, such as 'two-step-code' at sign-in. */
  constructor(message: string, public status: number, public need?: string) { super(message); }
}

async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(API_URL + path, {
    ...init,
    headers: { 'Content-Type': 'application/json', ...restaurantHeader(), ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(init?.headers ?? {}) },
  });
  if (res.status === 401 && token) onUnauthorized?.();
  if (res.status === 403) throw new ApiError("Your role can't do that.", 403);
  if (!res.ok) {
    let msg = `${res.status} ${res.statusText}`, need: string | undefined;
    try {
      const body = await res.json();
      need = body?.need;
      msg = body?.errors ? Object.values(body.errors).flat().join(' ') : body?.detail ?? body?.title ?? body ?? msg;
    } catch { /* not JSON */ }
    throw new ApiError(String(msg), res.status, need);
  }
  return res.status === 204 ? (undefined as T) : ((await res.json()) as T);
}

/** Sends a photo as multipart form data. On the web the picker gives a blob: URL; on phones a file URI. */
async function upload<T>(path: string, photo: Photo): Promise<T> {
  const form = new FormData();
  const type = photo.mimeType ?? 'image/jpeg';
  const name = photo.fileName ?? `photo.${type.split('/')[1] ?? 'jpg'}`;
  if (Platform.OS === 'web') form.append('file', await (await fetch(photo.uri)).blob(), name);
  else form.append('file', { uri: photo.uri, name, type } as unknown as Blob);
  const res = await fetch(API_URL + path, { method: 'POST', body: form, headers: { ...restaurantHeader(), ...(token ? { Authorization: `Bearer ${token}` } : {}) } });
  if (res.status === 401 && token) onUnauthorized?.();
  if (!res.ok) {
    let msg = `${res.status}`;
    try { const b = await res.json(); msg = (b.errors ? Object.values(b.errors as Record<string, string[]>).flat()[0] : null) ?? b.detail ?? b.title ?? msg; } catch { /* not JSON */ }
    throw new ApiError(msg, res.status);
  }
  return res.json();
}

const post = <T,>(path: string, body?: unknown) => call<T>(path, { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) });

export const api = {
  login: (username: string, password: string, code?: string) => post<LoginResponse>('/api/auth/login', { username, password, code }),
  changePassword: (currentPassword: string, newPassword: string) => post<LoginResponse>('/api/auth/password', { currentPassword, newPassword }),
  resetWithCode: (username: string, code: string, newPassword: string) => post<LoginResponse>('/api/auth/reset', { username, code, newPassword }),
  users: () => call<User[]>('/api/users'),
  addUser: (body: { username: string; displayName: string; password: string; role: Role; outletId: number; phone?: string }) => post<User>('/api/users', body),
  setUserRole: (userId: number, role: Role) => call<User>(`/api/users/${userId}/role`, { method: 'PUT', body: JSON.stringify({ role }) }),
  setUserPhone: (userId: number, phone: string) => call<User>(`/api/users/${userId}/phone`, { method: 'PUT', body: JSON.stringify({ phone }) }),
  onlineOrdering: (outletId: number) => call<{ open: boolean; hours?: string | null }>(`/api/outlets/${outletId}/online-ordering`),
  /** hours like 10:00-22:00; left out keeps them, empty means any time. */
  setOnlineOrdering: (outletId: number, open: boolean, hours?: string) => call<{ open: boolean; hours?: string | null }>(`/api/outlets/${outletId}/online-ordering`, { method: 'PUT', body: JSON.stringify({ open, hours }) }),
  zones: (outletId: number) => call<Zone[]>(`/api/outlets/${outletId}/delivery-zones`),
  saveZone: (outletId: number, z: Omit<Zone, 'id'> & { id?: number }) => z.id
    ? call<Zone>(`/api/outlets/${outletId}/delivery-zones/${z.id}`, { method: 'PUT', body: JSON.stringify(z) })
    : post<Zone>(`/api/outlets/${outletId}/delivery-zones`, z),
  lastAddress: (outletId: number, phone: string) =>
    call<{ customerName: string | null; address: string; note: string | null; zoneId: number | null }>(`/api/outlets/${outletId}/deliveries/last-address?phone=${encodeURIComponent(phone)}`),
  deliveries: (outletId: number) => call<Delivery[]>(`/api/outlets/${outletId}/deliveries`),
  assign: (outletId: number, id: number, riderId?: number) => post<Delivery>(`/api/outlets/${outletId}/deliveries/${id}/assign`, { riderId }),
  pickup: (outletId: number, id: number) => post<Delivery>(`/api/outlets/${outletId}/deliveries/${id}/pickup`),
  delivered: (outletId: number, id: number, body: { cashCollected?: number; latitude?: number; longitude?: number; reason?: string }) => post<Delivery>(`/api/outlets/${outletId}/deliveries/${id}/delivered`, body),
  failed: (outletId: number, id: number, reason: string) => post<Delivery>(`/api/outlets/${outletId}/deliveries/${id}/failed`, { reason }),
  riderLocation: (outletId: number, latitude: number, longitude: number, accuracy: number | null) =>
    post<void>(`/api/outlets/${outletId}/rider-location`, { latitude, longitude, accuracy }),
  dispatch: (outletId: number) => call<{ autoAssign: boolean; maxPerRider: number }>(`/api/outlets/${outletId}/dispatch`),
  setDispatch: (outletId: number, on: boolean) => call<{ autoAssign: boolean; maxPerRider: number }>(`/api/outlets/${outletId}/dispatch`, { method: 'PUT', body: JSON.stringify({ on }) }),
  assignNow: (outletId: number) => post<{ assigned: number }>(`/api/outlets/${outletId}/deliveries/auto-assign`),
  duty: (outletId: number) => call<{ onDuty: boolean; since: string | null }>(`/api/outlets/${outletId}/duty`),
  setDuty: (outletId: number, onDuty: boolean) => call<{ onDuty: boolean; since: string | null }>(`/api/outlets/${outletId}/duty`, { method: 'PUT', body: JSON.stringify({ onDuty }) }),
  decline: (outletId: number, id: number) => post<Delivery>(`/api/outlets/${outletId}/deliveries/${id}/decline`),
  riders: (outletId: number) => call<Rider[]>(`/api/outlets/${outletId}/riders`),
  registerDevice: (token: string, platform: string) => post<void>('/api/devices', { token, platform }),
  unregisterDevice: (token: string) => call<void>(`/api/devices?token=${encodeURIComponent(token)}`, { method: 'DELETE' }),
  smsGateway: (outletId: number) => call<SmsGateway>(`/api/outlets/${outletId}/sms-gateway`),
  saveSmsGateway: (outletId: number, g: { enabled: boolean; url: string; user: string; password: string }) =>
    call<SmsGateway>(`/api/outlets/${outletId}/sms-gateway`, { method: 'PUT', body: JSON.stringify(g) }),
  testSms: (outletId: number, phone: string) => post<{ sent: boolean }>(`/api/outlets/${outletId}/sms-gateway/test`, { phone }),
  alertLog: (outletId: number) => call<AlertLog[]>(`/api/outlets/${outletId}/alerts`),
  riderPay: (outletId: number) => call<PaySheet>(`/api/outlets/${outletId}/rider-pay`),
  savePayTerms: (outletId: number, basePay: number | null, perKm: number | null) =>
    call<PayTerms>(`/api/outlets/${outletId}/rider-pay/terms`, { method: 'PUT', body: JSON.stringify({ basePay, perKm }) }),
  payRider: (outletId: number, userId: number, method: string) => post<Payout>(`/api/outlets/${outletId}/riders/${userId}/payouts`, { method }),
  cashIn: (outletId: number, userId: number) => post<{ deliveries: number; amount: number; currency: string }>(`/api/outlets/${outletId}/riders/${userId}/cash-in`),
  resetCode: (userId: number) => post<{ code: string; expiresAt: string }>(`/api/users/${userId}/reset-code`),
  outlets: () => call<Outlet[]>('/api/outlets'),
  menu: (outletId: number) => call<MenuItem[]>(`/api/outlets/${outletId}/menu`),
  openOrders: (outletId: number) => call<Order[]>(`/api/outlets/${outletId}/orders?open=true`),
  placeOrder: (outletId: number, o: NewOrder) => post<Order>(`/api/outlets/${outletId}/orders`, o),
  /** from is the status on this screen, so a double tap or a second phone never skips a step. */
  advance: (outletId: number, orderId: number, from: OrderStatus) => post<Order>(`/api/outlets/${outletId}/orders/${orderId}/advance?from=${from}`),
  /** One step back after a wrong tap. */
  stepBack: (outletId: number, orderId: number, from: OrderStatus) => post<Order>(`/api/outlets/${outletId}/orders/${orderId}/back?from=${from}`),
  /** Managers: takes a dish that was sent back or ordered by mistake off a table's bill. */
  removeItem: (outletId: number, orderId: number, menuItemId: number, quantity: number, reason: string) =>
    post<Tab>(`/api/outlets/${outletId}/orders/${orderId}/remove-item`, { menuItemId, quantity, reason }),
  /** Moves an order forward to a status (never back); safe to repeat. Used by the kitchen to catch up after being offline. */
  kitchenStatus: (outletId: number, a: { orderId?: number; clientOrderId?: string; status: 'Preparing' | 'Ready' | 'Served'; at: string }) =>
    post<Order>(`/api/outlets/${outletId}/orders/kitchen-status`, a),
  kitchenLink: (outletId: number) => call<KitchenLinkInfo>(`/api/outlets/${outletId}/kitchen-link`),
  setKitchenLink: (outletId: number, address: string | null) =>
    call<KitchenLinkInfo>(`/api/outlets/${outletId}/kitchen-link`, { method: 'PUT', body: JSON.stringify({ address }) }),
  checkPayment: (outletId: number, orderId: number) => post<Order>(`/api/outlets/${outletId}/orders/${orderId}/payment/check`),
  retryPayment: (outletId: number, orderId: number, method: string) => post<Order>(`/api/outlets/${outletId}/orders/${orderId}/payment/retry`, { method }),
  settle: (outletId: number, orderId: number, method: 'Cash' | 'Card', reference?: string) =>
    post<Order>(`/api/outlets/${outletId}/orders/${orderId}/payment/settle`, { method, reference }),
  cancel: (outletId: number, orderId: number) => post<Order>(`/api/outlets/${outletId}/orders/${orderId}/cancel`),
  receipt: (outletId: number, orderId: number) => call<Receipt>(`/api/outlets/${outletId}/orders/${orderId}/receipt`),
  issueInvoice: (outletId: number, orderId: number, buyer: BuyerDetails) => post<Invoice>(`/api/outlets/${outletId}/orders/${orderId}/invoice`, buyer),
  invoice: (outletId: number, orderId: number) => call<Invoice>(`/api/outlets/${outletId}/orders/${orderId}/invoice`),
  orders: (outletId: number) => call<Order[]>(`/api/outlets/${outletId}/orders`),
  refunds: (outletId: number, orderId: number) => call<RefundSummary>(`/api/outlets/${outletId}/orders/${orderId}/refunds`),
  refundsDue: (outletId: number) => call<RefundDue[]>(`/api/outlets/${outletId}/refunds-due`),
  refundSent: (outletId: number, orderId: number, refundId: number) => post<Refund>(`/api/outlets/${outletId}/orders/${orderId}/refunds/${refundId}/sent`, {}),
  refund: (outletId: number, orderId: number, amount: number | null, reason: string, toWallet = false) =>
    post<Refund>(`/api/outlets/${outletId}/orders/${orderId}/refunds`, { amount, reason, toWallet }),
  sales: (outletId: number, from: string, to: string) => call<SalesSummary>(`/api/reports/sales?outletId=${outletId}&from=${from}&to=${to}&groupBy=Day`),
  rota: (outletId: number, week?: string) => call<Rota>(`/api/outlets/${outletId}/rota${week ? `?week=${week}` : ''}`),
  addShift: (outletId: number, s: ShiftInput) => post<{ id: number }>(`/api/outlets/${outletId}/rota/shifts`, s),
  removeShift: (outletId: number, id: number) => call<void>(`/api/outlets/${outletId}/rota/shifts/${id}`, { method: 'DELETE' }),
  copyWeek: (outletId: number, fromWeek: string, toWeek: string) => post<{ copied: number; skipped: number }>(`/api/outlets/${outletId}/rota/copy`, { fromWeek, toWeek }),
  publishWeek: (outletId: number, week: string) => post<{ published: number }>(`/api/outlets/${outletId}/rota/publish`, { week }),
  reprintInvoice: (outletId: number, orderId: number) => post<Invoice>(`/api/outlets/${outletId}/orders/${orderId}/invoice/print`),
  tables: (outletId: number) => call<TableInfo[]>(`/api/outlets/${outletId}/tables`),
  bookings: (outletId: number, date: string) => call<BookingDay>(`/api/outlets/${outletId}/bookings?date=${date}`),
  addBooking: (outletId: number, b: { name: string; phone: string; partySize: number; at: string; tableId?: number | null; note?: string | null }) =>
    post<Booking>(`/api/outlets/${outletId}/bookings`, b),
  seatBooking: (outletId: number, id: number, tableId?: number | null) => post<Booking>(`/api/outlets/${outletId}/bookings/${id}/seat`, { tableId: tableId ?? null }),
  cancelBooking: (outletId: number, id: number) => post<Booking>(`/api/outlets/${outletId}/bookings/${id}/cancel`),
  noShow: (outletId: number, id: number) => post<Booking>(`/api/outlets/${outletId}/bookings/${id}/no-show`),
  addWait: (outletId: number, w: { name: string; phone: string | null; partySize: number; quoteMinutes?: number | null }) => post<WaitEntry>(`/api/outlets/${outletId}/waitlist`, w),
  waitReady: (outletId: number, id: number) => post<{ entry: WaitEntry; texted: boolean }>(`/api/outlets/${outletId}/waitlist/${id}/ready`),
  seatWait: (outletId: number, id: number, tableId: number) => post<WaitEntry>(`/api/outlets/${outletId}/waitlist/${id}/seat`, { tableId }),
  waitLeft: (outletId: number, id: number) => post<WaitEntry>(`/api/outlets/${outletId}/waitlist/${id}/left`),
  setBookingSettings: (outletId: number, b: { bookings: boolean; hours: string | null; maxParty: number | null }) =>
    call<BookingSettings>(`/api/outlets/${outletId}/booking-settings`, { method: 'PUT', body: JSON.stringify(b) }),
  accountsPnl: (outletId: number) => call<AccountsPnl>(`/api/accounting/${outletId}/pnl`),
  accountsCash: (outletId: number) => call<{ closing: number; currency: string }>(`/api/accounting/${outletId}/ledger?account=1000`),
  accountsTax: (outletId: number) => call<{ taxName: string; net: number; currency: string }>(`/api/accounting/${outletId}/tax`),
  insights: () => call<{ outlets: OutletInsight[]; worst: { name: string; quantity: number }[] }>(`/api/insights`),
  ops: (outletId: number) => call<OutletOps>(`/api/outlets/${outletId}/ops`),
  startOps: (outletId: number, templateId: number) => post<OpsRun>(`/api/outlets/${outletId}/ops/runs`, { templateId }),
  opsRun: (outletId: number, runId: number) => call<OpsRun>(`/api/outlets/${outletId}/ops/runs/${runId}`),
  answerOps: (outletId: number, runId: number, index: number, ok: boolean | null, note: string | null) =>
    call<OpsRun>(`/api/outlets/${outletId}/ops/runs/${runId}/items/${index}`, { method: 'PUT', body: JSON.stringify({ ok, note }) }),
  opsPhoto: (outletId: number, runId: number, index: number, photo: Photo) => upload<OpsRun>(`/api/outlets/${outletId}/ops/runs/${runId}/items/${index}/photo`, photo),
  finishOps: (outletId: number, runId: number) => post<OpsRun>(`/api/outlets/${outletId}/ops/runs/${runId}/complete`),
  actionPhoto: (outletId: number, id: number, photo: Photo) => upload<OpsAction>(`/api/outlets/${outletId}/ops/actions/${id}/photo`, photo),
  actionDone: (outletId: number, id: number, note: string) => post<OpsAction>(`/api/outlets/${outletId}/ops/actions/${id}/done`, { note }),
  callDone: (outletId: number, tableId: number) => post<void>(`/api/outlets/${outletId}/tables/${tableId}/call/done`),
  qrOrdering: (outletId: number) => call<{ qrOrdering: boolean }>(`/api/outlets/${outletId}/table-qr`),
  setQrOrdering: (outletId: number, on: boolean) => call<unknown>(`/api/outlets/${outletId}/qr-ordering`, { method: 'PUT', body: JSON.stringify({ on }) }),
  addTable: (outletId: number, t: { name: string; seats: number; area?: string; sortOrder?: number }) => post<TableInfo>(`/api/outlets/${outletId}/tables`, t),
  openTab: (outletId: number, tableId: number, covers: number) => post<Tab>(`/api/outlets/${outletId}/tables/${tableId}/tabs`, { covers }),
  tab: (outletId: number, tabId: number) => call<Tab>(`/api/outlets/${outletId}/tabs/${tabId}`),
  updateTab: (outletId: number, tabId: number, change: { tableId?: number; covers?: number }) =>
    call<Tab>(`/api/outlets/${outletId}/tabs/${tabId}`, { method: 'PUT', body: JSON.stringify(change) }),
  billTab: (outletId: number, tabId: number, bills: BillRequest[]) => post<Tab>(`/api/outlets/${outletId}/tabs/${tabId}/bills`, { bills }),
  closeTab: (outletId: number, tabId: number, force = false) => post<Tab>(`/api/outlets/${outletId}/tabs/${tabId}/close`, { force }),
  channels: (outletId: number) => call<Channel[]>(`/api/outlets/${outletId}/channels`),
  discounts: (outletId: number) => call<Discount[]>(`/api/outlets/${outletId}/discounts`),
  setMarketing: (outletId: number, customerId: number, optIn: boolean) => call<Customer>(`/api/outlets/${outletId}/customers/${customerId}/marketing`, { method: 'PUT', body: JSON.stringify({ optIn }) }),
  sellGiftCard: (outletId: number, body: { amount: number; paymentMethod: string; buyerName?: string; recipientName?: string; recipientPhone?: string; message?: string }) =>
    post<GiftCard>(`/api/outlets/${outletId}/gift-cards`, body),
  wallet: (outletId: number, customerId: number) => call<Wallet>(`/api/outlets/${outletId}/wallet/${customerId}`),
  topUpWallet: (outletId: number, customerId: number, amount: number, paymentMethod: string) =>
    post<Wallet>(`/api/outlets/${outletId}/wallet/${customerId}/top-up`, { amount, paymentMethod }),
  walletCode: (outletId: number, customerId: number) => post<{ sent: boolean; phone: string; validMinutes: number }>(`/api/outlets/${outletId}/wallet/${customerId}/code`),
  payQr: (outletId: number) => call<{ url: string | null; name: string | null }>(`/api/outlets/${outletId}/pay-qr`),
  hotel: (outletId: number) => call<HotelBoard>(`/api/outlets/${outletId}/hotel`),
  hotelFree: (outletId: number, from: string, to: string, stayId?: number) => call<Vacancy[]>(`/api/outlets/${outletId}/hotel/free?from=${from}&to=${to}${stayId ? `&stayId=${stayId}` : ''}`),
  hotelInHouse: (outletId: number) => call<InHouseRoom[]>(`/api/outlets/${outletId}/hotel/in-house`),
  hotelBookings: (outletId: number) => call<StayRow[]>(`/api/outlets/${outletId}/hotel/stays?status=Booked`),
  hotelDiary: (outletId: number) => call<HotelDiary>(`/api/outlets/${outletId}/hotel/bookings?days=30`),
  openBills: (outletId: number) => call<StayRow[]>(`/api/outlets/${outletId}/hotel/stays?open=true`),
  bookService: (outletId: number, body: object) => post<ServiceBooking>(`/api/outlets/${outletId}/hotel/bookings`, body),
  /** confirm, decline, done or cancel. */
  serviceDo: (outletId: number, id: number, step: string, body: object) => post<ServiceBooking>(`/api/outlets/${outletId}/hotel/bookings/${id}/${step}`, body),
  stay: (outletId: number, id: number) => call<Stay>(`/api/outlets/${outletId}/hotel/stays/${id}`),
  bookStay: (outletId: number, body: object) => post<Stay>(`/api/outlets/${outletId}/hotel/stays`, body),
  /** One step on a stay: check-in, extras, payments, move, check-out, cancel. */
  stayDo: (outletId: number, id: number, step: string, body: object) => post<Stay>(`/api/outlets/${outletId}/hotel/stays/${id}/${step}`, body),
  addStayGuest: (outletId: number, id: number, body: object) => post<StayGuest>(`/api/outlets/${outletId}/hotel/stays/${id}/guests`, body),
  removeStayGuest: (outletId: number, guestId: number) => call<void>(`/api/outlets/${outletId}/hotel/guests/${guestId}`, { method: 'DELETE' }),
  guestInFnmis: (outletId: number, guestId: number) => call<StayGuest>(`/api/outlets/${outletId}/hotel/guests/${guestId}/fnmis`, { method: 'PUT', body: JSON.stringify({ done: true }) }),
  addVisitor: (outletId: number, id: number, body: object) => post<StayVisitor>(`/api/outlets/${outletId}/hotel/stays/${id}/visitors`, body),
  visitorLeft: (outletId: number, visitorId: number) => post<StayVisitor>(`/api/outlets/${outletId}/hotel/visitors/${visitorId}/left`),
  roomClean: (outletId: number, roomId: number) => call<void>(`/api/outlets/${outletId}/hotel/rooms/${roomId}/state`, { method: 'PUT', body: JSON.stringify({ state: 'Clean' }) }),
  khata: (outletId: number) => call<{ accounts: Khata[] }>(`/api/outlets/${outletId}/khata`),
  giftCard: (outletId: number, code: string) => call<GiftCard>(`/api/outlets/${outletId}/gift-cards/${encodeURIComponent(code.trim())}`),
  member: (outletId: number, phone: string) => call<Customer>(`/api/outlets/${outletId}/customers/lookup?phone=${encodeURIComponent(phone)}`),
  stock: (outletId: number) => call<Stock[]>(`/api/outlets/${outletId}/stock`),
  purchaseOrders: (outletId: number) => call<PurchaseOrder[]>(`/api/outlets/${outletId}/purchase-orders`),
  reorder: (outletId: number, ingredientId: number, supplierId?: number) =>
    post<PurchaseOrder>(`/api/outlets/${outletId}/purchase-orders`, { ingredientId, supplierId }),
  suppliers: (outletId: number) => call<Supplier[]>(`/api/outlets/${outletId}/suppliers`),
  setStockLevels: (outletId: number, ingredientId: number, parLevel: number, reorderAt: number | null) =>
    call<void>(`/api/outlets/${outletId}/stock/${ingredientId}`, { method: 'PUT', body: JSON.stringify({ parLevel, reorderAt }) }),
  stockCounts: (outletId: number) => call<StockCountList>(`/api/outlets/${outletId}/stock-counts`),
  countStock: (outletId: number, ingredientId: number, body: { quantity: number; reason: CountReason; note?: string }) =>
    post<StockCount>(`/api/outlets/${outletId}/stock/${ingredientId}/count`, body),
  undoCount: (outletId: number, id: number) => post<StockCount>(`/api/outlets/${outletId}/stock-counts/${id}/undo`),
  drafts: (outletId: number) => call<Reorder>(`/api/outlets/${outletId}/reorder`),
  setAutoReorder: (outletId: number, autoReorder: boolean) => call<Reorder>(`/api/outlets/${outletId}/reorder`, { method: 'PUT', body: JSON.stringify({ autoReorder }) }),
  suggestOrders: (outletId: number) => post<Reorder>(`/api/outlets/${outletId}/reorder/suggest`),
  editDraft: (outletId: number, id: number, quantity: number, supplierId: number | null) =>
    call<Reorder>(`/api/outlets/${outletId}/purchase-orders/${id}`, { method: 'PUT', body: JSON.stringify({ quantity, supplierId }) }),
  approveDrafts: (outletId: number, ids: number[]) => post<Reorder>(`/api/outlets/${outletId}/purchase-orders/approve`, { ids }),
  discardDraft: (outletId: number, id: number) => call<void>(`/api/outlets/${outletId}/purchase-orders/${id}`, { method: 'DELETE' }),
  waste: (outletId: number) => call<WasteList>(`/api/outlets/${outletId}/waste`),
  logWaste: (outletId: number, body: { ingredientId: number; quantity: number; reason: WasteReason; note?: string }) =>
    post<WasteEntry>(`/api/outlets/${outletId}/waste`, body),
  undoWaste: (outletId: number, id: number) => post<WasteEntry>(`/api/outlets/${outletId}/waste/${id}/undo`),
  cateringPrep: (outletId: number) => call<CateringPrep>(`/api/outlets/${outletId}/catering/prep?days=7`),
  cateringDelivered: (outletId: number, id: number) => post(`/api/outlets/${outletId}/catering/${id}/delivered`),
  complaints: (outletId: number) => call<OutletComplaints>(`/api/outlets/${outletId}/complaints`),
  logComplaint: (outletId: number, body: { name: string; phone: string | null; category: string; details: string; orderNumber: number | null; channel: string }) =>
    post(`/api/outlets/${outletId}/complaints`, body),
  replyComplaint: (outletId: number, id: number, text: string) => post(`/api/outlets/${outletId}/complaints/${id}/notes`, { text, public: true }),
  resolveComplaint: (outletId: number, id: number, body: { resolution: string; remedy: string; amount: number | null }) =>
    post(`/api/outlets/${outletId}/complaints/${id}/resolve`, body),
  equipment: (outletId: number) => call<OutletEquipment>(`/api/outlets/${outletId}/equipment`),
  reportProblem: (outletId: number, id: number, description: string, urgent: boolean) => post(`/api/outlets/${outletId}/equipment/${id}/report`, { description, urgent }),
  fixJob: (outletId: number, jobId: number, body: { note: string | null; vendor: string | null; cost: number | null; paidWith: string | null }) =>
    post(`/api/outlets/${outletId}/equipment/jobs/${jobId}/fix`, body),
  logService: (outletId: number, id: number, body: { note: string | null; vendor: string | null; cost: number | null; paidWith: string | null }) =>
    post(`/api/outlets/${outletId}/equipment/${id}/service`, body),
  mySwaps: () => call<MySwaps>('/api/me/swaps'),
  offerShift: (rotaShiftId: number, note: string | null) => post('/api/me/swaps', { rotaShiftId, note }),
  takeShift: (id: number) => post(`/api/me/swaps/${id}/take`),
  withdrawSwap: (id: number) => post(`/api/me/swaps/${id}/withdraw`),
  temps: (outletId: number) => call<OutletTemps>(`/api/outlets/${outletId}/temps`),
  logTemp: (outletId: number, sensorId: number, celsius: number, note: string | null) =>
    post<{ outOfRange: boolean }>(`/api/outlets/${outletId}/temps/readings`, { sensorId, celsius, note }),
  myTraining: () => call<MyCourse[]>('/api/me/training'),
  course: (id: number) => call<CourseToTake>(`/api/me/training/${id}`),
  submitQuiz: (id: number, answers: number[]) => post<QuizResult>(`/api/me/training/${id}/submit`, { answers }),
  teamTraining: (outletId: number) => call<TeamTraining>(`/api/outlets/${outletId}/training`),
  kitchenDeliveries: (outletId: number) => call<KitchenDeliveries>(`/api/outlets/${outletId}/kitchen-deliveries`),
  receiveKitchen: (outletId: number, id: number, lines?: { lineId: number; receivedQuantity: number }[]) =>
    post<KitchenDelivery>(`/api/outlets/${outletId}/kitchen-deliveries/${id}/receive`, { lines }),
  receive: (outletId: number, poId: number) => post<PurchaseOrder>(`/api/outlets/${outletId}/purchase-orders/${poId}/receive`),
  staff: (outletId: number) => call<Staff[]>(`/api/outlets/${outletId}/staff`),
  clock: (outletId: number, staffId: number, inOut: 'in' | 'out') => post<void>(`/api/outlets/${outletId}/staff/${staffId}/clock-${inOut}`),
  updateStaff: (outletId: number, staffId: number, body: StaffEdit) => call<void>(`/api/outlets/${outletId}/staff/${staffId}`, { method: 'PUT', body: JSON.stringify(body) }),
  staffDates: (outletId: number, staffId: number, joinedOn: string | null, leftOn: string | null) =>
    call<void>(`/api/outlets/${outletId}/staff/${staffId}/dates`, { method: 'PUT', body: JSON.stringify({ joinedOn, leftOn }) }),
  myClock: () => call<MyClock>('/api/me/clock'),
  clockMe: (inOut: 'in' | 'out', at: { latitude: number; longitude: number; accuracy: number | null } | null) => post<void>(`/api/me/clock-${inOut}`, at ?? {}),
  myPayslips: () => call<Payslip[]>('/api/me/payslips'),
  clocks: (outletId: number, staffId: number, month?: string) => call<ClockRecord[]>(`/api/outlets/${outletId}/staff/${staffId}/clocks${month ? `?month=${month}` : ''}`),
  addClock: (outletId: number, staffId: number, body: { clockIn: string; clockOut: string; note: string }) => post<ClockRecord>(`/api/outlets/${outletId}/staff/${staffId}/clocks`, body),
  fixClock: (outletId: number, id: number, body: { clockIn: string; clockOut: string | null; note: string }) =>
    call<ClockRecord>(`/api/outlets/${outletId}/staff/clocks/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  removeClock: (outletId: number, id: number) => call<void>(`/api/outlets/${outletId}/staff/clocks/${id}`, { method: 'DELETE' }),
  payrollTerms: (outletId: number) => call<PayrollSettings>(`/api/outlets/${outletId}/payroll/terms`),
  savePayrollTerms: (outletId: number, body: { terms?: PayrollTerms; clockRadiusM?: number }) =>
    call<PayrollSettings>(`/api/outlets/${outletId}/payroll/terms`, { method: 'PUT', body: JSON.stringify(body) }),
  payRuns: (outletId: number) => call<PayRunSummary[]>(`/api/outlets/${outletId}/payroll/runs`),
  payRun: (outletId: number, month: string) => post<PayRun>(`/api/outlets/${outletId}/payroll/runs`, { month }),
  editPayLine: (outletId: number, runId: number, lineId: number, body: { bonus: number; advance: number; note: string | null }) =>
    call<PayRun>(`/api/outlets/${outletId}/payroll/runs/${runId}/lines/${lineId}`, { method: 'PUT', body: JSON.stringify(body) }),
  finalizePayRun: (outletId: number, runId: number) => post<PayRun>(`/api/outlets/${outletId}/payroll/runs/${runId}/finalize`),
  payLinePaid: (outletId: number, runId: number, lineId: number, method: string) => post<PayRun>(`/api/outlets/${outletId}/payroll/runs/${runId}/lines/${lineId}/paid`, { method }),
};

const SYMBOL: Record<string, string> = { INR: '₹', NPR: 'Rs' };
export const money = (n: number, currency: string) =>
  `${SYMBOL[currency] ?? currency} ${Math.round(n).toLocaleString('en-IN')}`;

/** Mirrors the API's billing rules, so the cart can show the total before the order is placed. taxNote is a text key: show it with t(taxNote, { amount }). */
export function billPreview(countryCode: 'NP' | 'IN', menuSum: number) {
  if (countryCode === 'IN') {
    const tax = Math.round(menuSum * 0.05 * 100) / 100;
    return { total: menuSum + tax, tax, taxNote: 'Includes 5% GST of {amount}' };
  }
  const tax = menuSum - Math.round((menuSum / 1.13) * 100) / 100;
  return { total: menuSum, tax, taxNote: 'Includes 13% VAT of {amount}. No service charge.' };
}
