import { Router, Request, Response } from 'express';
import crypto from 'crypto';
import { store } from '../store.js';
import { emailService, stripeService, addRewardPoints, createTicketsForBooking } from '../services.js';
import { formatDateInput, formatDurationHours, formatPnr } from '../helpers.js';
import { requireAuth, setFlash } from '../middleware.js';

const router = Router();

function getAirportsSorted() {
  return [...store.airports]
    .sort((a, b) => a.city.localeCompare(b.city))
    .map(a => ({
      ...a,
      fullLocation: `${a.city}, ${a.country} (${a.iataCode})`,
    }));
}

// USER HOME / FLIGHT SEARCH
function handleHomeIndex(req: Request, res: Response) {
  const depIdRaw = req.query.departureAirportId;
  const arrIdRaw = req.query.arrivalAirportId;
  const depDateRaw = typeof req.query.departureDate === 'string' ? req.query.departureDate.trim() : '';
  const passengersRaw = req.query.passengers;

  const departureAirportId = depIdRaw ? Number(depIdRaw) : null;
  const arrivalAirportId = arrIdRaw ? Number(arrIdRaw) : null;
  const passengerCount = Math.max(1, Math.min(10, Number(passengersRaw) || 1));

  const airports = getAirportsSorted();

  let flights = store.flights.filter(f => f.status === 'Scheduled' || f.status === 'Delayed');
  if (departureAirportId) {
    flights = flights.filter(f => f.departureAirportId === departureAirportId);
  }
  if (arrivalAirportId) {
    flights = flights.filter(f => f.arrivalAirportId === arrivalAirportId);
  }
  if (depDateRaw) {
    flights = flights.filter(f => formatDateInput(f.departureTime) === depDateRaw);
  }
  flights = flights.filter(f => f.availableSeats >= passengerCount);
  flights.sort((a, b) => a.departureTime.getTime() - b.departureTime.getTime());

  const results = flights.map(f => {
    const depAirport = store.airports.find(a => a.airportId === f.departureAirportId)!;
    const arrAirport = store.airports.find(a => a.airportId === f.arrivalAirportId)!;
    return {
      flightId: f.flightId,
      flightNum: f.flightNum,
      departureTime: f.departureTime,
      arrivalTime: f.arrivalTime,
      basePrice: f.basePrice,
      availableSeats: f.availableSeats,
      status: f.status,
      departureAirportId: f.departureAirportId,
      departureAirportName: depAirport?.name ?? '',
      departureCity: depAirport?.city ?? '',
      departureIata: depAirport?.iataCode ?? '',
      departureCountry: depAirport?.country ?? '',
      arrivalAirportId: f.arrivalAirportId,
      arrivalAirportName: arrAirport?.name ?? '',
      arrivalCity: arrAirport?.city ?? '',
      arrivalIata: arrAirport?.iataCode ?? '',
      arrivalCountry: arrAirport?.country ?? '',
      durationHours: formatDurationHours(f.departureTime, f.arrivalTime),
      pricePerPassenger: f.basePrice,
      isAvailable: f.availableSeats > 0 && f.status === 'Scheduled',
    };
  });

  const tomorrow = new Date();
  tomorrow.setDate(tomorrow.getDate() + 1);

  res.render('user/home/index', {
    layout: 'layouts/user',
    title: 'Search Flights',
    airports,
    results,
    passengerCount,
    departureAirportId,
    arrivalAirportId,
    departureDate: depDateRaw || formatDateInput(tomorrow),
    hasExplicitDateFilter: Boolean(depDateRaw),
  });
}

router.get('/', handleHomeIndex);
router.get('/Home', handleHomeIndex);
router.get('/Home/Index', handleHomeIndex);

router.post('/Home/Search', (req, res) => {
  const params = new URLSearchParams();
  if (req.body.departureAirportId) params.set('departureAirportId', String(req.body.departureAirportId));
  if (req.body.arrivalAirportId) params.set('arrivalAirportId', String(req.body.arrivalAirportId));
  if (req.body.departureDate) params.set('departureDate', String(req.body.departureDate));
  params.set('passengers', String(req.body.passengers || 1));
  res.redirect(`/User/Home/Index?${params.toString()}`);
});

// FLIGHT DETAILS
function handleDetails(req: Request, res: Response) {
  const id = Number(req.params.id ?? req.query.id);
  const passengers = Math.max(1, Number(req.query.passengers) || 1);

  const flight = store.flights.find(f => f.flightId === id);
  if (!flight) {
    setFlash(req, 'error', 'Flight not found!');
    res.redirect('/User/Home/Index');
    return;
  }

  if (flight.status !== 'Scheduled' && flight.status !== 'Delayed') {
    setFlash(req, 'error', 'This flight is not available for booking.');
    res.redirect('/User/Home/Index');
    return;
  }

  const depAirport = store.airports.find(a => a.airportId === flight.departureAirportId)!;
  const arrAirport = store.airports.find(a => a.airportId === flight.arrivalAirportId)!;

  const seatClasses = store.flightSeatClasses
    .filter(fsc => fsc.flightId === flight.flightId)
    .map(fsc => {
      const sc = store.seatClasses.find(s => s.classId === fsc.classId)!;
      const className = sc?.className ?? 'Economy';
      return {
        classId: fsc.classId,
        className,
        price: fsc.finalPrice,
        availableSeats: fsc.availableSeats,
        classMultiplier: sc?.classMultiplier ?? 1,
        description:
          className === 'Economy'
            ? 'Standard seating with great value'
            : className === 'Business'
              ? 'Premium seating with extra legroom and amenities'
              : 'Luxury seating with exclusive service',
      };
    });

  res.render('user/home/details', {
    layout: 'layouts/user',
    title: 'Flight Details',
    passengers,
    flight: {
      flightId: flight.flightId,
      flightNum: flight.flightNum,
      departureTime: flight.departureTime,
      arrivalTime: flight.arrivalTime,
      basePrice: flight.basePrice,
      availableSeats: flight.availableSeats,
      status: flight.status,
      departureCity: depAirport?.city ?? '',
      departureAirportName: depAirport?.name ?? '',
      departureIata: depAirport?.iataCode ?? '',
      arrivalCity: arrAirport?.city ?? '',
      arrivalAirportName: arrAirport?.name ?? '',
      arrivalIata: arrAirport?.iataCode ?? '',
      durationHours: formatDurationHours(flight.departureTime, flight.arrivalTime),
      isAvailable: flight.availableSeats > 0 && flight.status === 'Scheduled',
      seatClasses,
    },
  });
}

router.get('/Home/Details', handleDetails);
router.get('/Home/Details/:id', handleDetails);

// BOOKING CREATE (GET)
router.get('/Booking/Create', requireAuth, (req, res) => {
  const flightId = Number(req.query.flightId);
  const classId = Number(req.query.classId);
  const passengersCount = Math.max(1, Number(req.query.passengers) || 1);

  const flight = store.flights.find(f => f.flightId === flightId);
  if (!flight) {
    setFlash(req, 'error', 'Flight not found!');
    res.redirect('/User/Home/Index');
    return;
  }

  const fsc = store.flightSeatClasses.find(x => x.flightId === flightId && x.classId === classId);
  if (!fsc || fsc.availableSeats < passengersCount) {
    setFlash(req, 'error', 'Not enough seats available!');
    res.redirect(`/User/Home/Details/${flightId}?passengers=${passengersCount}`);
    return;
  }

  const depAirport = store.airports.find(a => a.airportId === flight.departureAirportId)!;
  const arrAirport = store.airports.find(a => a.airportId === flight.arrivalAirportId)!;
  const seatClass = store.seatClasses.find(s => s.classId === classId)!;

  res.render('user/booking/create', {
    layout: 'layouts/user',
    title: 'Passenger Details',
    errors: [],
    model: {
      flightId,
      classId,
      passengerCount: passengersCount,
      flightNumber: flight.flightNum,
      route: `${depAirport.city} (${depAirport.iataCode}) → ${arrAirport.city} (${arrAirport.iataCode})`,
      departureTime: flight.departureTime,
      arrivalTime: flight.arrivalTime,
      pricePerPassenger: fsc.finalPrice,
      totalPrice: fsc.finalPrice * passengersCount,
      seatClassName: seatClass.className,
      passengers: Array.from({ length: passengersCount }, () => ({ fullName: '', passportNumber: '', age: 25 })),
    },
  });
});

// BOOKING CREATE (POST)
router.post('/Booking/Create', requireAuth, (req, res) => {
  const flightId = Number(req.body.FlightId ?? req.body.flightId);
  const classId = Number(req.body.ClassId ?? req.body.classId);
  const passengerCount = Math.max(1, Number(req.body.PassengerCount ?? req.body.passengerCount) || 1);

  const rawPassengers = Array.isArray(req.body.Passengers)
    ? req.body.Passengers
    : Array.isArray(req.body.passengers)
      ? req.body.passengers
      : [];

  const parsedPassengers = rawPassengers.map((p: any) => ({
    fullName: String(p?.FullName ?? p?.fullName ?? '').trim(),
    passportNumber: String(p?.PassportNumber ?? p?.passportNumber ?? '').trim(),
    age: Number(p?.Age ?? p?.age ?? 0),
  }));

  const flight = store.flights.find(f => f.flightId === flightId);
  if (!flight) {
    setFlash(req, 'error', 'Flight not found!');
    res.redirect('/User/Home/Index');
    return;
  }

  const fsc = store.flightSeatClasses.find(x => x.flightId === flightId && x.classId === classId);
  if (!fsc || fsc.availableSeats < passengerCount) {
    setFlash(req, 'error', 'Not enough seats available!');
    res.redirect(`/User/Home/Details/${flightId}?passengers=${passengerCount}`);
    return;
  }

  const errors: string[] = [];
  if (parsedPassengers.length !== passengerCount) {
    errors.push('Please enter details for all passengers.');
  }
  parsedPassengers.forEach((p: { fullName: string; passportNumber: string; age: number }, idx: number) => {
    if (!p.fullName) errors.push(`Passenger ${idx + 1}: Full name is required.`);
    if (!p.passportNumber) errors.push(`Passenger ${idx + 1}: Passport number is required.`);
    if (isNaN(p.age) || p.age < 0 || p.age > 120) errors.push(`Passenger ${idx + 1}: Valid age is required.`);
  });

  if (errors.length > 0) {
    const depAirport = store.airports.find(a => a.airportId === flight.departureAirportId)!;
    const arrAirport = store.airports.find(a => a.airportId === flight.arrivalAirportId)!;
    const seatClass = store.seatClasses.find(s => s.classId === classId)!;

    res.render('user/booking/create', {
      layout: 'layouts/user',
      title: 'Passenger Details',
      errors,
      model: {
        flightId,
        classId,
        passengerCount,
        flightNumber: flight.flightNum,
        route: `${depAirport.city} (${depAirport.iataCode}) → ${arrAirport.city} (${arrAirport.iataCode})`,
        departureTime: flight.departureTime,
        arrivalTime: flight.arrivalTime,
        pricePerPassenger: fsc.finalPrice,
        totalPrice: fsc.finalPrice * passengerCount,
        seatClassName: seatClass.className,
        passengers: parsedPassengers,
      },
    });
    return;
  }

  const userId = req.session.user!.userId;
  const booking = {
    bookingId: store.nextId('booking'),
    userId,
    flightId,
    bookingDate: new Date(),
    status: 'Pending' as const,
    totalPrice: fsc.finalPrice * passengerCount,
    discountApplied: false,
    pointsUsed: 0,
  };
  store.bookings.push(booking);

  for (const p of parsedPassengers) {
    store.passengers.push({
      passengerId: store.nextId('passenger'),
      fullName: p.fullName,
      passportNumber: p.passportNumber,
      age: p.age,
      bookingId: booking.bookingId,
      flightId,
      classId,
    });
  }

  fsc.availableSeats -= passengerCount;
  flight.availableSeats -= passengerCount;

  store.payments.push({
    payId: store.nextId('payment'),
    bookingId: booking.bookingId,
    amount: booking.totalPrice,
    payMethod: 'Pending',
    payStatus: 'Pending',
    payDate: new Date(),
    transactionRef: crypto.randomUUID(),
  });

  res.redirect(`/User/Booking/Payment?bookingId=${booking.bookingId}`);
});

// PAYMENT (GET)
router.get('/Booking/Payment', requireAuth, async (req, res) => {
  const bookingId = Number(req.query.bookingId);
  const booking = store.bookings.find(b => b.bookingId === bookingId);
  if (!booking) {
    setFlash(req, 'error', 'Booking not found!');
    res.redirect('/User/Home/Index');
    return;
  }

  const passengers = store.passengers.filter(p => p.bookingId === bookingId);
  const rewardAccount = store.rewardAccounts.find(r => r.userId === req.session.user!.userId);
  const paymentIntent = await stripeService.createPaymentIntent(booking.totalPrice);

  res.render('user/booking/payment', {
    layout: 'layouts/user',
    title: 'Payment',
    booking,
    passengers,
    pnr: formatPnr(booking.bookingId),
    amount: booking.totalPrice,
    stripeEnabled: stripeService.isConfigured(),
    stripePublishableKey: process.env.STRIPE_PUBLISHABLE_KEY ?? '',
    stripeClientSecret: paymentIntent.clientSecret,
    pointsBalance: rewardAccount?.pointsBalance ?? 0,
  });
});

// PAYMENT (POST - simulated / standard card processing)
router.post('/Booking/Payment', requireAuth, async (req, res) => {
  const bookingId = Number(req.body.BookingId ?? req.body.bookingId);
  const paymentMethod = String(req.body.PaymentMethod ?? req.body.paymentMethod ?? 'CreditCard');

  const payment = store.payments.find(p => p.bookingId === bookingId);
  const booking = store.bookings.find(b => b.bookingId === bookingId);
  if (!payment || !booking) {
    setFlash(req, 'error', 'Payment not found!');
    res.redirect('/User/Home/Index');
    return;
  }

  payment.payStatus = 'Completed';
  payment.payMethod = paymentMethod;
  payment.amount = booking.totalPrice;
  payment.payDate = new Date();
  payment.transactionRef = crypto.randomUUID();
  booking.status = 'Confirmed';

  createTicketsForBooking(booking);

  const user = store.users.find(u => u.userId === booking.userId);
  if (user) {
    await emailService.sendBookingConfirmationEmail(user.email, `${user.fName} ${user.lName}`, booking.bookingId);
  }
  addRewardPoints(req.session.user!.userId, payment.amount);

  setFlash(req, 'success', 'Payment successful! Your booking has been confirmed. ✈️');
  res.redirect(`/User/Booking/Confirmation?bookingId=${bookingId}`);
});

// PAYMENT SUCCESS (Stripe callback)
router.get('/Booking/PaymentSuccess', requireAuth, async (req, res) => {
  const paymentIntentId = String(req.query.paymentIntentId ?? '');
  const bookingId = Number(req.query.bookingId);
  const paymentIntent = await stripeService.getPaymentIntent(paymentIntentId);

  if (paymentIntent.status !== 'succeeded') {
    setFlash(req, 'error', 'Payment was not successful. Please try again.');
    res.redirect(`/User/Booking/Payment?bookingId=${bookingId}`);
    return;
  }

  const booking = store.bookings.find(b => b.bookingId === bookingId);
  const payment = store.payments.find(p => p.bookingId === bookingId);
  if (booking) {
    booking.status = 'Confirmed';
    if (payment) {
      payment.payStatus = 'Completed';
      payment.payMethod = 'CreditCard';
      payment.payDate = new Date();
      payment.transactionRef = paymentIntentId || crypto.randomUUID();
    }
    createTicketsForBooking(booking);
    const user = store.users.find(u => u.userId === booking.userId);
    if (user) {
      await emailService.sendBookingConfirmationEmail(user.email, `${user.fName} ${user.lName}`, booking.bookingId);
    }
    addRewardPoints(booking.userId, booking.totalPrice);
  }

  setFlash(req, 'success', 'Payment successful! Your booking has been confirmed. ✈️');
  res.redirect(`/User/Booking/Confirmation?bookingId=${bookingId}`);
});

function buildBookingConfirmationVM(bookingId: number) {
  const booking = store.bookings.find(b => b.bookingId === bookingId);
  if (!booking) return null;
  const flight = store.flights.find(f => f.flightId === booking.flightId)!;
  const depAirport = store.airports.find(a => a.airportId === flight.departureAirportId)!;
  const arrAirport = store.airports.find(a => a.airportId === flight.arrivalAirportId)!;
  const passengers = store.passengers.filter(p => p.bookingId === booking.bookingId);
  const firstClassId = passengers[0]?.classId ?? 1;
  const seatClass = store.seatClasses.find(s => s.classId === firstClassId)?.className ?? 'Economy';
  const tickets = store.tickets.filter(t => t.bookingId === booking.bookingId);

  return {
    bookingId: booking.bookingId,
    pnr: formatPnr(booking.bookingId),
    flightNumber: flight.flightNum,
    route: `${depAirport.city} (${depAirport.iataCode}) → ${arrAirport.city} (${arrAirport.iataCode})`,
    departureTime: flight.departureTime,
    arrivalTime: flight.arrivalTime,
    departureCity: depAirport.city,
    departureIata: depAirport.iataCode,
    arrivalCity: arrAirport.city,
    arrivalIata: arrAirport.iataCode,
    passengerCount: passengers.length,
    totalPrice: booking.totalPrice,
    seatClass,
    status: booking.status,
    bookingDate: booking.bookingDate,
    passengers: passengers.map((p, idx) => {
      const ticket = tickets.find(t => t.passengerId === p.passengerId);
      const fallbackSeat = `${idx + 1}${['A', 'B', 'C', 'D', 'E', 'F'][idx % 6]}`;
      return {
        fullName: p.fullName,
        passportNumber: p.passportNumber,
        age: p.age,
        seatNum: ticket?.seatNum ?? fallbackSeat,
      };
    }),
  };
}

// CONFIRMATION
router.get('/Booking/Confirmation', requireAuth, (req, res) => {
  const bookingId = Number(req.query.bookingId);
  const model = buildBookingConfirmationVM(bookingId);
  if (!model) {
    setFlash(req, 'error', 'Booking not found!');
    res.redirect('/User/Home/Index');
    return;
  }

  res.render('user/booking/confirmation', {
    layout: 'layouts/user',
    title: 'Booking Confirmation',
    model,
  });
});

// MY BOOKINGS
router.get('/Booking/MyBookings', requireAuth, (req, res) => {
  const userId = req.session.user!.userId;
  const userBookings = store.bookings
    .filter(b => b.userId === userId)
    .sort((a, b) => b.bookingDate.getTime() - a.bookingDate.getTime())
    .map(b => {
      const user = store.users.find(u => u.userId === b.userId)!;
      const flight = store.flights.find(f => f.flightId === b.flightId)!;
      const depAirport = store.airports.find(a => a.airportId === flight.departureAirportId)!;
      const arrAirport = store.airports.find(a => a.airportId === flight.arrivalAirportId)!;
      const payment = store.payments.find(p => p.bookingId === b.bookingId);
      const passengerCount = store.passengers.filter(p => p.bookingId === b.bookingId).length;
      return {
        bookingId: b.bookingId,
        pnr: formatPnr(b.bookingId),
        passengerName: `${user.fName} ${user.lName}`,
        email: user.email,
        flightNumber: flight.flightNum,
        departureIata: depAirport.iataCode,
        arrivalIata: arrAirport.iataCode,
        departureTime: flight.departureTime,
        bookingDate: b.bookingDate,
        passengerCount,
        totalPrice: b.totalPrice,
        status: b.status,
        paymentStatus: payment ? payment.payStatus : 'Not Paid',
        pointsUsed: b.pointsUsed,
        discountApplied: b.discountApplied,
      };
    });

  res.render('user/booking/my-bookings', {
    layout: 'layouts/user',
    title: 'My Bookings',
    bookings: userBookings,
  });
});

// CANCEL BOOKING
router.post('/Booking/Cancel/:id', requireAuth, (req, res) => {
  const bookingId = Number(req.params.id);
  const booking = store.bookings.find(b => b.bookingId === bookingId);

  if (!booking) {
    setFlash(req, 'error', 'Booking not found!');
    res.redirect('/User/Booking/MyBookings');
    return;
  }

  if (booking.status === 'Cancelled') {
    setFlash(req, 'warning', 'This booking is already cancelled.');
    res.redirect('/User/Booking/MyBookings');
    return;
  }

  if (booking.status === 'Completed') {
    setFlash(req, 'error', 'Cannot cancel a completed booking.');
    res.redirect('/User/Booking/MyBookings');
    return;
  }

  const flight = store.flights.find(f => f.flightId === booking.flightId);
  if (flight && flight.departureTime.getTime() < Date.now()) {
    setFlash(req, 'error', 'Cannot cancel a booking for a flight that has already departed.');
    res.redirect('/User/Booking/MyBookings');
    return;
  }

  if (booking.pointsUsed > 0) {
    const reward = store.rewardAccounts.find(r => r.userId === booking.userId);
    if (reward) reward.pointsBalance += booking.pointsUsed;
  }

  const payment = store.payments.find(p => p.bookingId === bookingId);
  if (payment && payment.payStatus === 'Completed') {
    payment.payStatus = 'Refunded';
    payment.payDate = new Date();
  }

  store.tickets = store.tickets.filter(t => t.bookingId !== bookingId);
  booking.status = 'Cancelled';

  setFlash(req, 'success', `Booking ${formatPnr(booking.bookingId)} has been cancelled successfully!`);
  res.redirect('/User/Booking/MyBookings');
});

// DOWNLOAD / VIEW TICKET
function handleDownloadTicket(req: Request, res: Response) {
  const bookingId = Number(req.params.id ?? req.query.id);
  const booking = store.bookings.find(b => b.bookingId === bookingId);

  if (!booking) {
    setFlash(req, 'error', 'Booking not found!');
    res.redirect('/User/Booking/MyBookings');
    return;
  }

  if (booking.userId !== req.session.user!.userId && req.session.user!.role !== 'Admin') {
    setFlash(req, 'error', 'You do not have access to this booking.');
    res.redirect('/User/Booking/MyBookings');
    return;
  }

  if (booking.status !== 'Confirmed' && booking.status !== 'Completed') {
    setFlash(req, 'error', 'Ticket is only available for confirmed bookings.');
    res.redirect('/User/Booking/MyBookings');
    return;
  }

  const model = buildBookingConfirmationVM(bookingId)!;
  res.render('user/booking/ticket', {
    layout: false,
    model,
  });
}

router.get('/Booking/DownloadTicket', requireAuth, handleDownloadTicket);
router.get('/Booking/DownloadTicket/:id', requireAuth, handleDownloadTicket);

// REWARDS INDEX
function handleRewardIndex(req: Request, res: Response) {
  const userId = req.session.user!.userId;
  let rewardAccount = store.rewardAccounts.find(r => r.userId === userId);
  if (!rewardAccount) {
    rewardAccount = {
      accountId: store.nextId('rewardAccount'),
      userId,
      pointsBalance: 0,
    };
    store.rewardAccounts.push(rewardAccount);
  }

  const transactions = store.pointsTransactions
    .filter(t => t.accountId === rewardAccount!.accountId)
    .sort((a, b) => b.date.getTime() - a.date.getTime())
    .map(t => ({
      ...t,
      description: t.description || `${t.type} points`,
      typeColor: t.type === 'Earned' ? 'success' : 'danger',
      typeIcon: t.type === 'Earned' ? 'fa-plus-circle' : 'fa-minus-circle',
    }));

  res.render('user/reward/index', {
    layout: 'layouts/user',
    title: 'My Rewards',
    pointsBalance: rewardAccount.pointsBalance,
    transactions,
  });
}

router.get('/Reward', requireAuth, handleRewardIndex);
router.get('/Reward/Index', requireAuth, handleRewardIndex);

// REWARD USE POINTS
router.post('/Reward/UsePoints', requireAuth, (req, res) => {
  const userId = req.session.user!.userId;
  const bookingId = Number(req.body.bookingId);
  const pointsToUse = Number(req.body.pointsToUse);

  const booking = store.bookings.find(b => b.bookingId === bookingId && b.userId === userId);
  if (!booking) {
    setFlash(req, 'error', 'Booking not found!');
    res.redirect('/User/Booking/MyBookings');
    return;
  }

  if (booking.status !== 'Pending') {
    setFlash(req, 'error', 'Cannot use points on this booking.');
    res.redirect('/User/Booking/MyBookings');
    return;
  }

  const rewardAccount = store.rewardAccounts.find(r => r.userId === userId);
  if (!rewardAccount || pointsToUse < 100 || rewardAccount.pointsBalance < pointsToUse) {
    setFlash(req, 'error', 'Not enough points!');
    res.redirect(`/User/Booking/Payment?bookingId=${bookingId}`);
    return;
  }

  const discount = Math.floor(pointsToUse / 100) * 10;
  const newTotal = booking.totalPrice - discount;
  if (newTotal < 0) {
    setFlash(req, 'error', 'Discount cannot exceed total price.');
    res.redirect(`/User/Booking/Payment?bookingId=${bookingId}`);
    return;
  }

  rewardAccount.pointsBalance -= pointsToUse;
  store.pointsTransactions.push({
    transactionId: store.nextId('pointsTransaction'),
    accountId: rewardAccount.accountId,
    points: -pointsToUse,
    type: 'Redeemed',
    date: new Date(),
    description: `Redeemed ${pointsToUse} points for $${discount} discount`,
  });

  booking.totalPrice = newTotal;
  booking.pointsUsed = pointsToUse;
  booking.discountApplied = true;

  const payment = store.payments.find(p => p.bookingId === bookingId);
  if (payment) {
    payment.amount = newTotal;
  }

  setFlash(req, 'success', `Used ${pointsToUse} points and saved $${discount} on your booking!`);
  res.redirect(`/User/Booking/Payment?bookingId=${bookingId}`);
});

export default router;
