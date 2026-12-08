import crypto from 'crypto';
import { store, Booking, Ticket } from './store.js';

export const emailService = {
  async sendConfirmationEmail(toEmail: string, userName: string, confirmLink: string): Promise<void> {
    console.log(`[Mock EmailService] Confirmation email to ${toEmail} (${userName}): ${confirmLink}`);
  },
  async sendOtpEmail(toEmail: string, userName: string, otpCode: string): Promise<void> {
    console.log(`[Mock EmailService] OTP email to ${toEmail} (${userName}): OTP = ${otpCode}`);
  },
  async sendResetPasswordEmail(toEmail: string, userName: string, resetLink: string): Promise<void> {
    console.log(`[Mock EmailService] Password reset email to ${toEmail} (${userName}): ${resetLink}`);
  },
  async sendBookingConfirmationEmail(toEmail: string, userName: string, bookingId: number): Promise<void> {
    console.log(`[Mock EmailService] Booking confirmation email to ${toEmail} (${userName}) for Booking #${bookingId}`);
  },
};

export const stripeService = {
  isConfigured(): boolean {
    return Boolean(process.env.STRIPE_SECRET_KEY && process.env.STRIPE_PUBLISHABLE_KEY);
  },
  async createPaymentIntent(amount: number) {
    return {
      id: `pi_mock_${crypto.randomBytes(8).toString('hex')}`,
      clientSecret: `pi_mock_secret_${crypto.randomBytes(12).toString('hex')}`,
      amount: Math.round(amount * 100),
      status: 'requires_payment_method',
    };
  },
  async getPaymentIntent(paymentIntentId: string) {
    return {
      id: paymentIntentId,
      status: 'succeeded',
    };
  },
};

export function addRewardPoints(userId: number, amount: number): void {
  const pointsToAdd = Math.floor(amount);
  let rewardAccount = store.rewardAccounts.find(r => r.userId === userId);
  if (!rewardAccount) {
    rewardAccount = {
      accountId: store.nextId('rewardAccount'),
      userId,
      pointsBalance: 0,
    };
    store.rewardAccounts.push(rewardAccount);
  }
  rewardAccount.pointsBalance += pointsToAdd;
  store.pointsTransactions.push({
    transactionId: store.nextId('pointsTransaction'),
    accountId: rewardAccount.accountId,
    points: pointsToAdd,
    type: 'Earned',
    date: new Date(),
    description: `Earned ${pointsToAdd} points from booking`,
  });
}

export function createTicketsForBooking(booking: Booking): Ticket[] {
  const passengers = store.passengers.filter(p => p.bookingId === booking.bookingId);
  const existingTickets = store.tickets.filter(t => t.bookingId === booking.bookingId);
  let seatCounter = existingTickets.length + 1;
  const letters = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ';
  const created: Ticket[] = [];

  for (const passenger of passengers) {
    const exists = existingTickets.some(t => t.passengerId === passenger.passengerId);
    if (!exists) {
      const seatLetter = letters[Math.floor(Math.random() * letters.length)];
      const ticket: Ticket = {
        ticketId: store.nextId('ticket'),
        bookingId: booking.bookingId,
        passengerId: passenger.passengerId,
        issueDate: new Date(),
        seatNum: `${String(seatCounter).padStart(2, '0')}${seatLetter}`,
        qrCode: crypto.randomUUID(),
      };
      store.tickets.push(ticket);
      created.push(ticket);
      seatCounter++;
    }
  }
  return created;
}
