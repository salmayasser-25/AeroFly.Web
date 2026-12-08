import crypto from 'crypto';

export function hashPassword(password: string): string {
  return crypto.createHash('sha256').update(password, 'utf8').digest('base64');
}

export function generateToken(): string {
  return crypto.randomBytes(32).toString('hex');
}

export function generateOtp(): string {
  return crypto.randomInt(100000, 999999).toString();
}

export function formatPnr(bookingId: number): string {
  return `AF${String(bookingId).padStart(6, '0')}`;
}

export function pad2(n: number): string {
  return String(n).padStart(2, '0');
}

export function formatTimeHHmm(d: Date): string {
  return `${pad2(d.getHours())}:${pad2(d.getMinutes())}`;
}

export function formatDateInput(d: Date | string | null | undefined): string {
  if (!d) return '';
  const dt = typeof d === 'string' ? new Date(d) : d;
  if (isNaN(dt.getTime())) return '';
  return `${dt.getFullYear()}-${pad2(dt.getMonth() + 1)}-${pad2(dt.getDate())}`;
}

export function formatDateTimeLocalInput(d: Date | string | null | undefined): string {
  if (!d) return '';
  const dt = typeof d === 'string' ? new Date(d) : d;
  if (isNaN(dt.getTime())) return '';
  return `${dt.getFullYear()}-${pad2(dt.getMonth() + 1)}-${pad2(dt.getDate())}T${pad2(dt.getHours())}:${pad2(dt.getMinutes())}`;
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

export function formatDdMmmYyyy(d: Date): string {
  return `${pad2(d.getDate())} ${MONTHS[d.getMonth()]} ${d.getFullYear()}`;
}

export function formatDdMmmYyyyHHmm(d: Date): string {
  return `${formatDdMmmYyyy(d)} ${formatTimeHHmm(d)}`;
}

export function formatDdMmYyyyHHmm(d: Date): string {
  return `${pad2(d.getDate())}/${pad2(d.getMonth() + 1)}/${d.getFullYear()} ${formatTimeHHmm(d)}`;
}

export function formatDdMmYyyy(d: Date): string {
  return `${pad2(d.getDate())}/${pad2(d.getMonth() + 1)}/${d.getFullYear()}`;
}

export function formatDdMmHHmm(d: Date): string {
  return `${pad2(d.getDate())}/${pad2(d.getMonth() + 1)} ${formatTimeHHmm(d)}`;
}

export function formatDurationHours(dep: Date, arr: Date): string {
  const diffMs = Math.max(0, arr.getTime() - dep.getTime());
  const totalMinutes = Math.floor(diffMs / 60000);
  const hours = Math.floor(totalMinutes / 60);
  const mins = totalMinutes % 60;
  return `${hours}h ${mins}m`;
}

export function formatDurationColon(dep: Date, arr: Date): string {
  const diffMs = Math.max(0, arr.getTime() - dep.getTime());
  const totalMinutes = Math.floor(diffMs / 60000);
  const hours = Math.floor(totalMinutes / 60);
  const mins = totalMinutes % 60;
  return `${pad2(hours)}:${pad2(mins)}`;
}

export function formatCurrency(val: number, decimals = 2): string {
  return val.toLocaleString('en-US', {
    minimumFractionDigits: decimals,
    maximumFractionDigits: decimals,
  });
}

export function getBookingStatusColor(status: string): string {
  switch (status) {
    case 'Confirmed': return 'success';
    case 'Pending': return 'warning';
    case 'Cancelled': return 'danger';
    case 'Completed': return 'info';
    default: return 'secondary';
  }
}

export function getPaymentStatusColor(status: string): string {
  switch (status) {
    case 'Completed': return 'success';
    case 'Pending': return 'warning';
    case 'Failed': return 'danger';
    case 'Refunded': return 'info';
    default: return 'secondary';
  }
}

export function computeAccountAge(day: number, month: number, year: number): string {
  const created = new Date(year, month - 1, day);
  const days = Math.max(0, Math.floor((Date.now() - created.getTime()) / (1000 * 60 * 60 * 24)));
  if (days < 30) return `${days} days`;
  if (days < 365) return `${Math.floor(days / 30)} months`;
  return `${Math.floor(days / 365)} years`;
}
