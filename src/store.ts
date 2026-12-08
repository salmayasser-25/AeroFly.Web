import crypto from 'crypto';
import { hashPassword } from './helpers.js';

export interface User {
  userId: number;
  fName: string;
  lName: string;
  email: string;
  password: string;
  createdDay: number;
  createdMonth: number;
  createdYear: number;
  emailConfirmed: boolean;
  emailConfirmToken: string | null;
  emailConfirmTokenExpiry: Date | null;
  otpCode: string | null;
  otpExpiry: Date | null;
  otpVerified: boolean;
  resetPasswordToken: string | null;
  resetPasswordTokenExpiry: Date | null;
  accessFailedCount: number;
  lockoutEnd: Date | null;
  lastLoginDate: Date | null;
}

export interface Admin {
  adminId: number;
  userId: number;
  adminLevel: string;
  permissions: string;
}

export interface RewardAccount {
  accountId: number;
  userId: number;
  pointsBalance: number;
}

export interface PointsTransaction {
  transactionId: number;
  accountId: number;
  points: number;
  type: 'Earned' | 'Redeemed';
  date: Date;
  description: string;
}

export interface Airport {
  airportId: number;
  name: string;
  city: string;
  country: string;
  iataCode: string;
  latitude: number;
  longitude: number;
}

export interface SeatClass {
  classId: number;
  className: string;
  classMultiplier: number;
}

export interface Flight {
  flightId: number;
  flightNum: string;
  departureAirportId: number;
  arrivalAirportId: number;
  departureTime: Date;
  arrivalTime: Date;
  basePrice: number;
  availableSeats: number;
  status: 'Scheduled' | 'Delayed' | 'Cancelled' | 'Completed';
}

export interface FlightSeatClass {
  flightId: number;
  classId: number;
  availableSeats: number;
  finalPrice: number;
}

export interface Booking {
  bookingId: number;
  userId: number;
  flightId: number;
  bookingDate: Date;
  status: 'Pending' | 'Confirmed' | 'Cancelled' | 'Completed';
  totalPrice: number;
  discountApplied: boolean;
  pointsUsed: number;
}

export interface Passenger {
  passengerId: number;
  fullName: string;
  passportNumber: string;
  age: number;
  bookingId: number;
  flightId: number;
  classId: number;
}

export interface Payment {
  payId: number;
  bookingId: number;
  amount: number;
  payMethod: string;
  payStatus: 'Pending' | 'Completed' | 'Failed' | 'Refunded';
  payDate: Date;
  transactionRef: string;
}

export interface Ticket {
  ticketId: number;
  bookingId: number;
  passengerId: number;
  issueDate: Date;
  seatNum: string;
  qrCode: string;
}

function addDaysAndHours(days: number, hours: number): Date {
  const d = new Date();
  d.setDate(d.getDate() + days);
  d.setHours(d.getHours() + hours);
  return d;
}

function addDays(days: number): Date {
  const d = new Date();
  d.setDate(d.getDate() + days);
  return d;
}

class InMemoryStore {
  users: User[] = [];
  admins: Admin[] = [];
  rewardAccounts: RewardAccount[] = [];
  pointsTransactions: PointsTransaction[] = [];
  airports: Airport[] = [];
  seatClasses: SeatClass[] = [];
  flights: Flight[] = [];
  flightSeatClasses: FlightSeatClass[] = [];
  bookings: Booking[] = [];
  passengers: Passenger[] = [];
  payments: Payment[] = [];
  tickets: Ticket[] = [];

  private nextIds = {
    user: 1,
    admin: 1,
    rewardAccount: 1,
    pointsTransaction: 1,
    airport: 1,
    seatClass: 1,
    flight: 1,
    booking: 1,
    passenger: 1,
    payment: 1,
    ticket: 1,
  };

  constructor() {
    this.seed();
  }

  nextId(key: keyof typeof this.nextIds): number {
    return this.nextIds[key]++;
  }

  private seed() {
    const now = new Date();

    // 1. Admin User
    const adminUser: User = {
      userId: this.nextId('user'),
      fName: 'Admin',
      lName: 'AeroFly',
      email: 'admin@aerofly.com',
      password: hashPassword('Admin@123'),
      createdDay: now.getDate(),
      createdMonth: now.getMonth() + 1,
      createdYear: now.getFullYear(),
      emailConfirmed: true,
      emailConfirmToken: null,
      emailConfirmTokenExpiry: null,
      otpCode: null,
      otpExpiry: null,
      otpVerified: true,
      resetPasswordToken: null,
      resetPasswordTokenExpiry: null,
      accessFailedCount: 0,
      lockoutEnd: null,
      lastLoginDate: null,
    };
    this.users.push(adminUser);
    this.admins.push({
      adminId: this.nextId('admin'),
      userId: adminUser.userId,
      adminLevel: 'SuperAdmin',
      permissions: 'All',
    });
    const adminReward: RewardAccount = {
      accountId: this.nextId('rewardAccount'),
      userId: adminUser.userId,
      pointsBalance: 1000,
    };
    this.rewardAccounts.push(adminReward);

    // 2. Sample User (John Doe)
    const sampleUser: User = {
      userId: this.nextId('user'),
      fName: 'John',
      lName: 'Doe',
      email: 'john@example.com',
      password: hashPassword('John@123'),
      createdDay: now.getDate(),
      createdMonth: now.getMonth() + 1,
      createdYear: now.getFullYear(),
      emailConfirmed: true,
      emailConfirmToken: null,
      emailConfirmTokenExpiry: null,
      otpCode: null,
      otpExpiry: null,
      otpVerified: true,
      resetPasswordToken: null,
      resetPasswordTokenExpiry: null,
      accessFailedCount: 0,
      lockoutEnd: null,
      lastLoginDate: null,
    };
    this.users.push(sampleUser);
    const userReward: RewardAccount = {
      accountId: this.nextId('rewardAccount'),
      userId: sampleUser.userId,
      pointsBalance: 500,
    };
    this.rewardAccounts.push(userReward);

    this.pointsTransactions.push(
      {
        transactionId: this.nextId('pointsTransaction'),
        accountId: userReward.accountId,
        points: 800,
        type: 'Earned',
        date: addDays(-3),
        description: 'Earned 800 points from booking AF505',
      },
      {
        transactionId: this.nextId('pointsTransaction'),
        accountId: userReward.accountId,
        points: -300,
        type: 'Redeemed',
        date: addDays(-2),
        description: 'Redeemed 300 points for $30 discount',
      }
    );

    // 3. Seed Airports
    const airportData: Omit<Airport, 'airportId'>[] = [
      { name: 'Cairo International Airport', city: 'Cairo', country: 'Egypt', iataCode: 'CAI', latitude: 30.1219, longitude: 31.4056 },
      { name: 'Dubai International Airport', city: 'Dubai', country: 'UAE', iataCode: 'DXB', latitude: 25.2532, longitude: 55.3657 },
      { name: 'London Heathrow Airport', city: 'London', country: 'UK', iataCode: 'LHR', latitude: 51.4700, longitude: -0.4543 },
      { name: 'John F. Kennedy Airport', city: 'New York', country: 'USA', iataCode: 'JFK', latitude: 40.6413, longitude: -73.7781 },
      { name: 'Paris Charles de Gaulle', city: 'Paris', country: 'France', iataCode: 'CDG', latitude: 49.0097, longitude: 2.5479 },
      { name: 'Tokyo Haneda Airport', city: 'Tokyo', country: 'Japan', iataCode: 'HND', latitude: 35.5494, longitude: 139.7798 },
      { name: 'Rome Fiumicino Airport', city: 'Rome', country: 'Italy', iataCode: 'FCO', latitude: 41.8003, longitude: 12.2389 },
      { name: 'Singapore Changi Airport', city: 'Singapore', country: 'Singapore', iataCode: 'SIN', latitude: 1.3644, longitude: 103.9915 },
      { name: 'Istanbul Airport', city: 'Istanbul', country: 'Turkey', iataCode: 'IST', latitude: 41.2600, longitude: 28.7420 },
      { name: 'Frankfurt Airport', city: 'Frankfurt', country: 'Germany', iataCode: 'FRA', latitude: 50.1109, longitude: 8.6821 },
      { name: 'Amsterdam Schiphol', city: 'Amsterdam', country: 'Netherlands', iataCode: 'AMS', latitude: 52.3105, longitude: 4.7683 },
      { name: 'Barcelona Airport', city: 'Barcelona', country: 'Spain', iataCode: 'BCN', latitude: 41.2974, longitude: 2.0833 },
    ];
    for (const a of airportData) {
      this.airports.push({ airportId: this.nextId('airport'), ...a });
    }
    const byIata = (code: string) => this.airports.find(a => a.iataCode === code)!;

    // 4. Seed Seat Classes
    const seatClassData: Omit<SeatClass, 'classId'>[] = [
      { className: 'Economy', classMultiplier: 1.0 },
      { className: 'Business', classMultiplier: 2.5 },
      { className: 'First Class', classMultiplier: 4.0 },
    ];
    for (const sc of seatClassData) {
      this.seatClasses.push({ classId: this.nextId('seatClass'), ...sc });
    }

    // 5. Seed Flights
    const flightSeeds: Omit<Flight, 'flightId'>[] = [
      { flightNum: 'AF101', departureAirportId: byIata('CAI').airportId, arrivalAirportId: byIata('DXB').airportId, departureTime: addDaysAndHours(1, 8), arrivalTime: addDaysAndHours(1, 12), basePrice: 350, availableSeats: 150, status: 'Scheduled' },
      { flightNum: 'AF202', departureAirportId: byIata('DXB').airportId, arrivalAirportId: byIata('LHR').airportId, departureTime: addDaysAndHours(2, 10), arrivalTime: addDaysAndHours(2, 14), basePrice: 450, availableSeats: 120, status: 'Scheduled' },
      { flightNum: 'AF303', departureAirportId: byIata('LHR').airportId, arrivalAirportId: byIata('JFK').airportId, departureTime: addDaysAndHours(3, 9), arrivalTime: addDaysAndHours(3, 13), basePrice: 550, availableSeats: 100, status: 'Scheduled' },
      { flightNum: 'AF404', departureAirportId: byIata('JFK').airportId, arrivalAirportId: byIata('CDG').airportId, departureTime: addDaysAndHours(4, 7), arrivalTime: addDaysAndHours(4, 11), basePrice: 500, availableSeats: 130, status: 'Scheduled' },
      { flightNum: 'AF505', departureAirportId: byIata('CDG').airportId, arrivalAirportId: byIata('HND').airportId, departureTime: addDaysAndHours(5, 6), arrivalTime: addDaysAndHours(5, 14), basePrice: 800, availableSeats: 80, status: 'Scheduled' },
      { flightNum: 'AF606', departureAirportId: byIata('FCO').airportId, arrivalAirportId: byIata('SIN').airportId, departureTime: addDaysAndHours(6, 8), arrivalTime: addDaysAndHours(6, 16), basePrice: 750, availableSeats: 90, status: 'Scheduled' },
      { flightNum: 'AF909', departureAirportId: byIata('SIN').airportId, arrivalAirportId: byIata('HND').airportId, departureTime: addDaysAndHours(3, 12), arrivalTime: addDaysAndHours(3, 18), basePrice: 650, availableSeats: 95, status: 'Scheduled' },
      { flightNum: 'AF707', departureAirportId: byIata('CAI').airportId, arrivalAirportId: byIata('LHR').airportId, departureTime: addDaysAndHours(1, 14), arrivalTime: addDaysAndHours(1, 18), basePrice: 400, availableSeats: 110, status: 'Delayed' },
      { flightNum: 'AF808', departureAirportId: byIata('DXB').airportId, arrivalAirportId: byIata('FCO').airportId, departureTime: addDaysAndHours(-1, 6), arrivalTime: addDaysAndHours(-1, 10), basePrice: 380, availableSeats: 45, status: 'Completed' },
      { flightNum: 'AF110', departureAirportId: byIata('CAI').airportId, arrivalAirportId: byIata('IST').airportId, departureTime: addDaysAndHours(1, 6), arrivalTime: addDaysAndHours(1, 8), basePrice: 200, availableSeats: 160, status: 'Scheduled' },
      { flightNum: 'AF111', departureAirportId: byIata('IST').airportId, arrivalAirportId: byIata('FRA').airportId, departureTime: addDaysAndHours(2, 9), arrivalTime: addDaysAndHours(2, 11), basePrice: 250, availableSeats: 140, status: 'Scheduled' },
      { flightNum: 'AF112', departureAirportId: byIata('FRA').airportId, arrivalAirportId: byIata('AMS').airportId, departureTime: addDaysAndHours(3, 8), arrivalTime: addDaysAndHours(3, 9), basePrice: 150, availableSeats: 170, status: 'Scheduled' },
      { flightNum: 'AF113', departureAirportId: byIata('AMS').airportId, arrivalAirportId: byIata('BCN').airportId, departureTime: addDaysAndHours(4, 10), arrivalTime: addDaysAndHours(4, 12), basePrice: 180, availableSeats: 155, status: 'Scheduled' },
      { flightNum: 'AF114', departureAirportId: byIata('BCN').airportId, arrivalAirportId: byIata('CDG').airportId, departureTime: addDaysAndHours(5, 11), arrivalTime: addDaysAndHours(5, 13), basePrice: 190, availableSeats: 145, status: 'Scheduled' },
      { flightNum: 'AF115', departureAirportId: byIata('CDG').airportId, arrivalAirportId: byIata('FCO').airportId, departureTime: addDaysAndHours(6, 12), arrivalTime: addDaysAndHours(6, 14), basePrice: 220, availableSeats: 135, status: 'Scheduled' },
      { flightNum: 'AF116', departureAirportId: byIata('FCO').airportId, arrivalAirportId: byIata('DXB').airportId, departureTime: addDaysAndHours(7, 13), arrivalTime: addDaysAndHours(7, 17), basePrice: 420, availableSeats: 125, status: 'Scheduled' },
      { flightNum: 'AF117', departureAirportId: byIata('DXB').airportId, arrivalAirportId: byIata('SIN').airportId, departureTime: addDaysAndHours(8, 14), arrivalTime: addDaysAndHours(8, 22), basePrice: 580, availableSeats: 105, status: 'Scheduled' },
      { flightNum: 'AF118', departureAirportId: byIata('SIN').airportId, arrivalAirportId: byIata('HND').airportId, departureTime: addDaysAndHours(9, 15), arrivalTime: addDaysAndHours(9, 21), basePrice: 600, availableSeats: 100, status: 'Scheduled' },
      { flightNum: 'AF119', departureAirportId: byIata('HND').airportId, arrivalAirportId: byIata('LHR').airportId, departureTime: addDaysAndHours(10, 16), arrivalTime: addDaysAndHours(10, 20), basePrice: 720, availableSeats: 110, status: 'Scheduled' },
      { flightNum: 'AF120', departureAirportId: byIata('LHR').airportId, arrivalAirportId: byIata('JFK').airportId, departureTime: addDaysAndHours(11, 17), arrivalTime: addDaysAndHours(11, 21), basePrice: 500, availableSeats: 115, status: 'Scheduled' },
    ];

    for (const f of flightSeeds) {
      const flight: Flight = { flightId: this.nextId('flight'), ...f };
      this.flights.push(flight);
      for (const sc of this.seatClasses) {
        this.flightSeatClasses.push({
          flightId: flight.flightId,
          classId: sc.classId,
          availableSeats: Math.floor(flight.availableSeats / 3),
          finalPrice: Math.round(flight.basePrice * sc.classMultiplier * 100) / 100,
        });
      }
    }

    const flightByNum = (num: string) => this.flights.find(f => f.flightNum === num)!;
    const economy = this.seatClasses.find(s => s.className === 'Economy')!;
    const business = this.seatClasses.find(s => s.className === 'Business')!;

    // 6. Seed Bookings
    // Booking 1: Admin - Confirmed (AF101)
    const f1 = flightByNum('AF101');
    const b1: Booking = {
      bookingId: this.nextId('booking'),
      userId: adminUser.userId,
      flightId: f1.flightId,
      bookingDate: addDays(-2),
      status: 'Confirmed',
      totalPrice: 350,
      discountApplied: false,
      pointsUsed: 0,
    };
    this.bookings.push(b1);
    const p1: Passenger = { passengerId: this.nextId('passenger'), fullName: 'Ahmed Mohamed', passportNumber: 'A1234567', age: 35, bookingId: b1.bookingId, flightId: f1.flightId, classId: economy.classId };
    const p2: Passenger = { passengerId: this.nextId('passenger'), fullName: 'Sara Ahmed', passportNumber: 'A1234568', age: 32, bookingId: b1.bookingId, flightId: f1.flightId, classId: economy.classId };
    this.passengers.push(p1, p2);
    this.payments.push({ payId: this.nextId('payment'), bookingId: b1.bookingId, amount: 350, payMethod: 'CreditCard', payStatus: 'Completed', payDate: addDays(-2), transactionRef: crypto.randomUUID() });
    this.tickets.push(
      { ticketId: this.nextId('ticket'), bookingId: b1.bookingId, passengerId: p1.passengerId, issueDate: addDays(-2), seatNum: '12A', qrCode: crypto.randomUUID() },
      { ticketId: this.nextId('ticket'), bookingId: b1.bookingId, passengerId: p2.passengerId, issueDate: addDays(-2), seatNum: '12B', qrCode: crypto.randomUUID() }
    );

    // Booking 2: John Doe - Pending (AF202)
    const f2 = flightByNum('AF202');
    const b2: Booking = {
      bookingId: this.nextId('booking'),
      userId: sampleUser.userId,
      flightId: f2.flightId,
      bookingDate: addDays(-1),
      status: 'Pending',
      totalPrice: 1125,
      discountApplied: false,
      pointsUsed: 0,
    };
    this.bookings.push(b2);
    const p3: Passenger = { passengerId: this.nextId('passenger'), fullName: 'John Doe', passportNumber: 'B9876543', age: 40, bookingId: b2.bookingId, flightId: f2.flightId, classId: business.classId };
    this.passengers.push(p3);
    this.payments.push({ payId: this.nextId('payment'), bookingId: b2.bookingId, amount: 1125, payMethod: 'PayPal', payStatus: 'Pending', payDate: addDays(-1), transactionRef: crypto.randomUUID() });

    // Booking 3: John Doe - Cancelled (AF303)
    const f3 = flightByNum('AF303');
    const b3: Booking = {
      bookingId: this.nextId('booking'),
      userId: sampleUser.userId,
      flightId: f3.flightId,
      bookingDate: addDays(-5),
      status: 'Cancelled',
      totalPrice: 550,
      discountApplied: false,
      pointsUsed: 100,
    };
    this.bookings.push(b3);
    const p4: Passenger = { passengerId: this.nextId('passenger'), fullName: 'Jane Doe', passportNumber: 'C4567890', age: 28, bookingId: b3.bookingId, flightId: f3.flightId, classId: economy.classId };
    this.passengers.push(p4);
    this.payments.push({ payId: this.nextId('payment'), bookingId: b3.bookingId, amount: 550, payMethod: 'CreditCard', payStatus: 'Refunded', payDate: addDays(-4), transactionRef: crypto.randomUUID() });

    // Booking 4: Admin - Completed (AF404)
    const f4 = flightByNum('AF404');
    const b4: Booking = {
      bookingId: this.nextId('booking'),
      userId: adminUser.userId,
      flightId: f4.flightId,
      bookingDate: addDays(-10),
      status: 'Completed',
      totalPrice: 500,
      discountApplied: true,
      pointsUsed: 200,
    };
    this.bookings.push(b4);
    const p5: Passenger = { passengerId: this.nextId('passenger'), fullName: 'Khaled Hassan', passportNumber: 'D2468135', age: 45, bookingId: b4.bookingId, flightId: f4.flightId, classId: economy.classId };
    this.passengers.push(p5);
    this.payments.push({ payId: this.nextId('payment'), bookingId: b4.bookingId, amount: 400, payMethod: 'CreditCard', payStatus: 'Completed', payDate: addDays(-10), transactionRef: crypto.randomUUID() });

    // Booking 5: John Doe - Confirmed (AF505)
    const f5 = flightByNum('AF505');
    const b5: Booking = {
      bookingId: this.nextId('booking'),
      userId: sampleUser.userId,
      flightId: f5.flightId,
      bookingDate: addDays(-3),
      status: 'Confirmed',
      totalPrice: 800,
      discountApplied: false,
      pointsUsed: 0,
    };
    this.bookings.push(b5);
    const p6: Passenger = { passengerId: this.nextId('passenger'), fullName: 'John Doe', passportNumber: 'B9876543', age: 40, bookingId: b5.bookingId, flightId: f5.flightId, classId: economy.classId };
    const p7: Passenger = { passengerId: this.nextId('passenger'), fullName: 'Emily Doe', passportNumber: 'E1357924', age: 34, bookingId: b5.bookingId, flightId: f5.flightId, classId: economy.classId };
    this.passengers.push(p6, p7);
    this.payments.push({ payId: this.nextId('payment'), bookingId: b5.bookingId, amount: 800, payMethod: 'CreditCard', payStatus: 'Completed', payDate: addDays(-3), transactionRef: crypto.randomUUID() });
    this.tickets.push(
      { ticketId: this.nextId('ticket'), bookingId: b5.bookingId, passengerId: p6.passengerId, issueDate: addDays(-3), seatNum: '01A', qrCode: crypto.randomUUID() },
      { ticketId: this.nextId('ticket'), bookingId: b5.bookingId, passengerId: p7.passengerId, issueDate: addDays(-3), seatNum: '02B', qrCode: crypto.randomUUID() }
    );
  }
}

export const store = new InMemoryStore();
