import { Router, Request, Response } from 'express';
import { store } from '../store.js';
import { computeAccountAge, formatDateInput, formatDurationColon, formatPnr } from '../helpers.js';
import { requireAdmin, setFlash } from '../middleware.js';

const router = Router();
router.use(requireAdmin);

function getAirportList() {
  return [...store.airports]
    .sort((a, b) => a.city.localeCompare(b.city))
    .map(a => ({ ...a, fullLocation: `${a.city}, ${a.country} (${a.iataCode})` }));
}

// ==================== DASHBOARD ====================
function handleDashboard(req: Request, res: Response) {
  const totalFlights = store.flights.length;
  const totalBookings = store.bookings.length;
  const activeUsers = store.users.filter(u => u.emailConfirmed && (!u.lockoutEnd || u.lockoutEnd.getTime() <= Date.now())).length;
  const totalRevenue = store.payments
    .filter(p => p.payStatus === 'Completed')
    .reduce((sum, p) => sum + p.amount, 0);

  res.render('admin/dashboard/index', {
    layout: 'layouts/admin',
    title: 'Dashboard',
    stats: { totalFlights, totalBookings, activeUsers, totalRevenue },
  });
}

router.get('/', handleDashboard);
router.get('/Dashboard', handleDashboard);
router.get('/Dashboard/Index', handleDashboard);

// ==================== FLIGHTS ====================
function handleFlightsIndex(req: Request, res: Response) {
  const searchTerm = typeof req.query.searchTerm === 'string' ? req.query.searchTerm.trim().toLowerCase() : '';
  const status = typeof req.query.status === 'string' ? req.query.status.trim() : '';
  const fromDate = typeof req.query.fromDate === 'string' ? req.query.fromDate.trim() : '';
  const toDate = typeof req.query.toDate === 'string' ? req.query.toDate.trim() : '';

  let list = [...store.flights];
  if (searchTerm) {
    list = list.filter(f => {
      const dep = store.airports.find(a => a.airportId === f.departureAirportId);
      const arr = store.airports.find(a => a.airportId === f.arrivalAirportId);
      return (
        f.flightNum.toLowerCase().includes(searchTerm) ||
        (dep?.city.toLowerCase().includes(searchTerm) ?? false) ||
        (arr?.city.toLowerCase().includes(searchTerm) ?? false) ||
        (dep?.iataCode.toLowerCase().includes(searchTerm) ?? false) ||
        (arr?.iataCode.toLowerCase().includes(searchTerm) ?? false)
      );
    });
  }
  if (status) list = list.filter(f => f.status === status);
  if (fromDate) list = list.filter(f => formatDateInput(f.departureTime) >= fromDate);
  if (toDate) list = list.filter(f => formatDateInput(f.departureTime) <= toDate);

  list.sort((a, b) => a.departureTime.getTime() - b.departureTime.getTime());

  const flights = list.map(f => {
    const dep = store.airports.find(a => a.airportId === f.departureAirportId);
    const arr = store.airports.find(a => a.airportId === f.arrivalAirportId);
    return {
      ...f,
      departureAirportName: dep?.name ?? '',
      arrivalAirportName: arr?.name ?? '',
      departureIataCode: dep?.iataCode ?? '',
      arrivalIataCode: arr?.iataCode ?? '',
      durationHours: formatDurationColon(f.departureTime, f.arrivalTime),
    };
  });

  res.render('admin/flight/index', {
    layout: 'layouts/admin',
    title: 'Flights Management',
    flights,
    filters: { searchTerm: req.query.searchTerm ?? '', status, fromDate, toDate },
  });
}

router.get('/Flight', handleFlightsIndex);
router.get('/Flight/Index', handleFlightsIndex);

router.get('/Flight/Create', (req, res) => {
  const dep = new Date(Date.now() + 2 * 3600 * 1000);
  const arr = new Date(Date.now() + 4 * 3600 * 1000);
  res.render('admin/flight/create', {
    layout: 'layouts/admin',
    title: 'Add New Flight',
    airports: getAirportList(),
    errors: [],
    fieldErrors: {},
    form: {
      flightNum: '',
      departureTime: dep,
      arrivalTime: arr,
      departureAirportId: '',
      arrivalAirportId: '',
      basePrice: '',
      availableSeats: '',
      status: 'Scheduled',
    },
  });
});

router.post('/Flight/Create', (req, res) => {
  const flightNum = String(req.body.FlightNum ?? req.body.flightNum ?? '').trim().toUpperCase();
  const departureTime = new Date(String(req.body.DepartureTime ?? req.body.departureTime ?? ''));
  const arrivalTime = new Date(String(req.body.ArrivalTime ?? req.body.arrivalTime ?? ''));
  const departureAirportId = Number(req.body.DepartureAirportId ?? req.body.departureAirportId);
  const arrivalAirportId = Number(req.body.ArrivalAirportId ?? req.body.arrivalAirportId);
  const basePrice = Number(req.body.BasePrice ?? req.body.basePrice);
  const availableSeats = Number(req.body.AvailableSeats ?? req.body.availableSeats);
  const status = String(req.body.Status ?? req.body.status ?? 'Scheduled') as 'Scheduled' | 'Delayed' | 'Cancelled' | 'Completed';

  const fieldErrors: Record<string, string> = {};
  if (!flightNum || flightNum.length < 3 || flightNum.length > 10) fieldErrors.FlightNum = 'Flight number must be 3-10 characters.';
  if (isNaN(departureTime.getTime())) fieldErrors.DepartureTime = 'Departure time is required.';
  if (isNaN(arrivalTime.getTime())) fieldErrors.ArrivalTime = 'Arrival time is required.';
  else if (departureTime >= arrivalTime) fieldErrors.ArrivalTime = 'Arrival time must be after departure time.';
  if (!departureAirportId) fieldErrors.DepartureAirportId = 'Departure airport is required.';
  if (!arrivalAirportId) fieldErrors.ArrivalAirportId = 'Arrival airport is required.';
  else if (departureAirportId === arrivalAirportId) fieldErrors.ArrivalAirportId = 'Departure and arrival airports must be different.';
  if (isNaN(basePrice) || basePrice < 0) fieldErrors.BasePrice = 'Base price must be non-negative.';
  if (isNaN(availableSeats) || availableSeats < 0 || availableSeats > 500) fieldErrors.AvailableSeats = 'Available seats must be 0-500.';

  if (Object.keys(fieldErrors).length > 0) {
    res.render('admin/flight/create', {
      layout: 'layouts/admin',
      title: 'Add New Flight',
      airports: getAirportList(),
      errors: [],
      fieldErrors,
      form: { flightNum, departureTime, arrivalTime, departureAirportId, arrivalAirportId, basePrice, availableSeats, status },
    });
    return;
  }

  const flight = {
    flightId: store.nextId('flight'),
    flightNum,
    departureTime,
    arrivalTime,
    basePrice,
    status,
    departureAirportId,
    arrivalAirportId,
    availableSeats,
  };
  store.flights.push(flight);

  for (const sc of store.seatClasses) {
    store.flightSeatClasses.push({
      flightId: flight.flightId,
      classId: sc.classId,
      availableSeats: Math.floor(flight.availableSeats / 3),
      finalPrice: Math.round(flight.basePrice * sc.classMultiplier * 100) / 100,
    });
  }

  setFlash(req, 'success', `Flight ${flight.flightNum} has been created successfully! ✈️`);
  res.redirect('/Admin/Flight/Index');
});

router.get('/Flight/Edit/:id', (req, res) => {
  const id = Number(req.params.id);
  const flight = store.flights.find(f => f.flightId === id);
  if (!flight) {
    setFlash(req, 'error', 'Flight not found!');
    res.redirect('/Admin/Flight/Index');
    return;
  }

  res.render('admin/flight/edit', {
    layout: 'layouts/admin',
    title: 'Edit Flight',
    flightId: id,
    airports: getAirportList(),
    errors: [],
    fieldErrors: {},
    form: { ...flight },
  });
});

router.post('/Flight/Edit/:id', (req, res) => {
  const id = Number(req.params.id);
  const flight = store.flights.find(f => f.flightId === id);
  if (!flight) {
    setFlash(req, 'error', 'Flight not found!');
    res.redirect('/Admin/Flight/Index');
    return;
  }

  const flightNum = String(req.body.FlightNum ?? req.body.flightNum ?? '').trim().toUpperCase();
  const departureTime = new Date(String(req.body.DepartureTime ?? req.body.departureTime ?? ''));
  const arrivalTime = new Date(String(req.body.ArrivalTime ?? req.body.arrivalTime ?? ''));
  const departureAirportId = Number(req.body.DepartureAirportId ?? req.body.departureAirportId);
  const arrivalAirportId = Number(req.body.ArrivalAirportId ?? req.body.arrivalAirportId);
  const basePrice = Number(req.body.BasePrice ?? req.body.basePrice);
  const availableSeats = Number(req.body.AvailableSeats ?? req.body.availableSeats);
  const status = String(req.body.Status ?? req.body.status ?? 'Scheduled') as 'Scheduled' | 'Delayed' | 'Cancelled' | 'Completed';

  const fieldErrors: Record<string, string> = {};
  if (!flightNum || flightNum.length < 3 || flightNum.length > 10) fieldErrors.FlightNum = 'Flight number must be 3-10 characters.';
  if (isNaN(departureTime.getTime())) fieldErrors.DepartureTime = 'Departure time is required.';
  if (isNaN(arrivalTime.getTime())) fieldErrors.ArrivalTime = 'Arrival time is required.';
  else if (departureTime >= arrivalTime) fieldErrors.ArrivalTime = 'Arrival time must be after departure time.';
  if (departureAirportId === arrivalAirportId) fieldErrors.ArrivalAirportId = 'Departure and arrival airports must be different.';

  if (Object.keys(fieldErrors).length > 0) {
    res.render('admin/flight/edit', {
      layout: 'layouts/admin',
      title: 'Edit Flight',
      flightId: id,
      airports: getAirportList(),
      errors: [],
      fieldErrors,
      form: { flightNum, departureTime, arrivalTime, departureAirportId, arrivalAirportId, basePrice, availableSeats, status },
    });
    return;
  }

  flight.flightNum = flightNum;
  flight.departureTime = departureTime;
  flight.arrivalTime = arrivalTime;
  flight.basePrice = basePrice;
  flight.status = status;
  flight.departureAirportId = departureAirportId;
  flight.arrivalAirportId = arrivalAirportId;
  flight.availableSeats = availableSeats;

  setFlash(req, 'success', `Flight ${flight.flightNum} has been updated successfully! ✈️`);
  res.redirect('/Admin/Flight/Index');
});

router.get('/Flight/Delete/:id', (req, res) => {
  const id = Number(req.params.id);
  const flight = store.flights.find(f => f.flightId === id);
  if (!flight) {
    setFlash(req, 'error', 'Flight not found!');
    res.redirect('/Admin/Flight/Index');
    return;
  }
  const dep = store.airports.find(a => a.airportId === flight.departureAirportId);
  const arr = store.airports.find(a => a.airportId === flight.arrivalAirportId);

  res.render('admin/flight/delete', {
    layout: 'layouts/admin',
    title: 'Delete Flight',
    flight: {
      ...flight,
      departureAirportName: dep?.name ?? '',
      arrivalAirportName: arr?.name ?? '',
      departureIataCode: dep?.iataCode ?? '',
      arrivalIataCode: arr?.iataCode ?? '',
      durationHours: formatDurationColon(flight.departureTime, flight.arrivalTime),
    },
  });
});

router.post('/Flight/DeleteConfirmed', (req, res) => {
  const id = Number(req.body.id);
  const flight = store.flights.find(f => f.flightId === id);
  if (!flight) {
    setFlash(req, 'error', 'Flight not found!');
    res.redirect('/Admin/Flight/Index');
    return;
  }

  const hasBookings = store.bookings.some(b => b.flightId === id);
  if (hasBookings) {
    setFlash(req, 'error', `Cannot delete flight '${flight.flightNum}' because it has bookings!`);
    res.redirect('/Admin/Flight/Index');
    return;
  }

  store.flightSeatClasses = store.flightSeatClasses.filter(fsc => fsc.flightId !== id);
  store.flights = store.flights.filter(f => f.flightId !== id);

  setFlash(req, 'success', `Flight ${flight.flightNum} has been deleted successfully! 🗑️`);
  res.redirect('/Admin/Flight/Index');
});

router.post('/Flight/ToggleStatus/:id', (req, res) => {
  const id = Number(req.params.id);
  const flight = store.flights.find(f => f.flightId === id);
  if (!flight) {
    res.json({ success: false, message: 'Flight not found' });
    return;
  }
  const statuses: Array<'Scheduled' | 'Delayed' | 'Cancelled' | 'Completed'> = ['Scheduled', 'Delayed', 'Cancelled', 'Completed'];
  const nextIndex = (statuses.indexOf(flight.status) + 1) % statuses.length;
  flight.status = statuses[nextIndex];
  res.json({ success: true, newStatus: flight.status });
});

// ==================== AIRPORTS ====================
function handleAirportsIndex(req: Request, res: Response) {
  const airports = [...store.airports].sort((a, b) => a.country.localeCompare(b.country) || a.city.localeCompare(b.city));
  res.render('admin/airport/index', {
    layout: 'layouts/admin',
    title: 'Airports Management',
    airports,
  });
}

router.get('/Airport', handleAirportsIndex);
router.get('/Airport/Index', handleAirportsIndex);

router.get('/Airport/Create', (req, res) => {
  res.render('admin/airport/create', {
    layout: 'layouts/admin',
    title: 'Add New Airport',
    fieldErrors: {},
    form: { name: '', iataCode: '', city: '', country: '', latitude: '', longitude: '' },
  });
});

router.post('/Airport/Create', (req, res) => {
  const name = String(req.body.Name ?? req.body.name ?? '').trim();
  const iataCode = String(req.body.IataCode ?? req.body.iataCode ?? '').trim().toUpperCase();
  const city = String(req.body.City ?? req.body.city ?? '').trim();
  const country = String(req.body.Country ?? req.body.country ?? '').trim();
  const latitude = Number(req.body.Latitude ?? req.body.latitude);
  const longitude = Number(req.body.Longitude ?? req.body.longitude);

  const fieldErrors: Record<string, string> = {};
  if (!name) fieldErrors.Name = 'Airport name is required.';
  if (!iataCode || iataCode.length !== 3) fieldErrors.IataCode = 'IATA code must be 3 letters.';
  if (store.airports.some(a => a.iataCode.toUpperCase() === iataCode)) {
    fieldErrors.IataCode = 'This IATA code is already used by another airport.';
  }
  if (!city) fieldErrors.City = 'City is required.';
  if (!country) fieldErrors.Country = 'Country is required.';
  if (isNaN(latitude) || latitude < -90 || latitude > 90) fieldErrors.Latitude = 'Latitude must be between -90 and 90.';
  if (isNaN(longitude) || longitude < -180 || longitude > 180) fieldErrors.Longitude = 'Longitude must be between -180 and 180.';

  if (Object.keys(fieldErrors).length > 0) {
    res.render('admin/airport/create', {
      layout: 'layouts/admin',
      title: 'Add New Airport',
      fieldErrors,
      form: { name, iataCode, city, country, latitude, longitude },
    });
    return;
  }

  const airport = {
    airportId: store.nextId('airport'),
    name,
    city,
    country,
    iataCode,
    latitude,
    longitude,
  };
  store.airports.push(airport);

  setFlash(req, 'success', `Airport '${airport.name}' has been created successfully! ✈️`);
  res.redirect('/Admin/Airport/Index');
});

router.get('/Airport/Edit/:id', (req, res) => {
  const id = Number(req.params.id);
  const airport = store.airports.find(a => a.airportId === id);
  if (!airport) {
    setFlash(req, 'error', 'Airport not found!');
    res.redirect('/Admin/Airport/Index');
    return;
  }

  res.render('admin/airport/edit', {
    layout: 'layouts/admin',
    title: 'Edit Airport',
    fieldErrors: {},
    form: { ...airport },
  });
});

router.post('/Airport/Edit/:id', (req, res) => {
  const id = Number(req.params.id);
  const airport = store.airports.find(a => a.airportId === id);
  if (!airport) {
    setFlash(req, 'error', 'Airport not found!');
    res.redirect('/Admin/Airport/Index');
    return;
  }

  const name = String(req.body.Name ?? req.body.name ?? '').trim();
  const iataCode = String(req.body.IataCode ?? req.body.iataCode ?? '').trim().toUpperCase();
  const city = String(req.body.City ?? req.body.city ?? '').trim();
  const country = String(req.body.Country ?? req.body.country ?? '').trim();
  const latitude = Number(req.body.Latitude ?? req.body.latitude);
  const longitude = Number(req.body.Longitude ?? req.body.longitude);

  const fieldErrors: Record<string, string> = {};
  if (!name) fieldErrors.Name = 'Airport name is required.';
  if (!iataCode || iataCode.length !== 3) fieldErrors.IataCode = 'IATA code must be 3 letters.';
  if (store.airports.some(a => a.iataCode.toUpperCase() === iataCode && a.airportId !== id)) {
    fieldErrors.IataCode = 'This IATA code is already used by another airport.';
  }
  if (!city) fieldErrors.City = 'City is required.';
  if (!country) fieldErrors.Country = 'Country is required.';

  if (Object.keys(fieldErrors).length > 0) {
    res.render('admin/airport/edit', {
      layout: 'layouts/admin',
      title: 'Edit Airport',
      fieldErrors,
      form: { airportId: id, name, iataCode, city, country, latitude, longitude },
    });
    return;
  }

  airport.name = name;
  airport.iataCode = iataCode;
  airport.city = city;
  airport.country = country;
  airport.latitude = latitude;
  airport.longitude = longitude;

  setFlash(req, 'success', `Airport '${airport.name}' has been updated successfully! ✈️`);
  res.redirect('/Admin/Airport/Index');
});

router.get('/Airport/Delete/:id', (req, res) => {
  const id = Number(req.params.id);
  const airport = store.airports.find(a => a.airportId === id);
  if (!airport) {
    setFlash(req, 'error', 'Airport not found!');
    res.redirect('/Admin/Airport/Index');
    return;
  }

  res.render('admin/airport/delete', {
    layout: 'layouts/admin',
    title: 'Delete Airport',
    airport,
  });
});

router.post('/Airport/DeleteConfirmed', (req, res) => {
  const id = Number(req.body.AirportId ?? req.body.id);
  const airport = store.airports.find(a => a.airportId === id);
  if (!airport) {
    setFlash(req, 'error', 'Airport not found!');
    res.redirect('/Admin/Airport/Index');
    return;
  }

  const hasFlights = store.flights.some(f => f.departureAirportId === id || f.arrivalAirportId === id);
  if (hasFlights) {
    setFlash(req, 'error', `Cannot delete airport '${airport.name}' because it has associated flights! ✈️`);
    res.redirect('/Admin/Airport/Index');
    return;
  }

  store.airports = store.airports.filter(a => a.airportId !== id);
  setFlash(req, 'success', `Airport '${airport.name}' has been deleted successfully! 🗑️`);
  res.redirect('/Admin/Airport/Index');
});

// ==================== BOOKINGS ====================
function handleBookingsIndex(req: Request, res: Response) {
  const searchTerm = typeof req.query.searchTerm === 'string' ? req.query.searchTerm.trim().toLowerCase() : '';
  const status = typeof req.query.status === 'string' ? req.query.status.trim() : '';
  const paymentStatus = typeof req.query.paymentStatus === 'string' ? req.query.paymentStatus.trim() : '';
  const fromDate = typeof req.query.fromDate === 'string' ? req.query.fromDate.trim() : '';
  const toDate = typeof req.query.toDate === 'string' ? req.query.toDate.trim() : '';

  let list = store.bookings.map(b => {
    const user = store.users.find(u => u.userId === b.userId)!;
    const flight = store.flights.find(f => f.flightId === b.flightId)!;
    const dep = store.airports.find(a => a.airportId === flight.departureAirportId)!;
    const arr = store.airports.find(a => a.airportId === flight.arrivalAirportId)!;
    const payment = store.payments.find(p => p.bookingId === b.bookingId);
    const passengerCount = store.passengers.filter(p => p.bookingId === b.bookingId).length;
    return {
      bookingId: b.bookingId,
      pnr: formatPnr(b.bookingId),
      passengerName: `${user.fName} ${user.lName}`,
      email: user.email,
      flightNumber: flight.flightNum,
      departureIata: dep.iataCode,
      arrivalIata: arr.iataCode,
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

  if (searchTerm) {
    list = list.filter(
      b =>
        b.passengerName.toLowerCase().includes(searchTerm) ||
        b.email.toLowerCase().includes(searchTerm) ||
        b.flightNumber.toLowerCase().includes(searchTerm) ||
        b.pnr.toLowerCase().includes(searchTerm)
    );
  }
  if (status) list = list.filter(b => b.status === status);
  if (paymentStatus) list = list.filter(b => b.paymentStatus === paymentStatus);
  if (fromDate) list = list.filter(b => formatDateInput(b.bookingDate) >= fromDate);
  if (toDate) list = list.filter(b => formatDateInput(b.bookingDate) <= toDate);

  list.sort((a, b) => b.bookingDate.getTime() - a.bookingDate.getTime());

  res.render('admin/booking/index', {
    layout: 'layouts/admin',
    title: 'Bookings Management',
    bookings: list,
    statuses: ['Pending', 'Confirmed', 'Cancelled', 'Completed'],
    paymentStatuses: ['Pending', 'Completed', 'Failed', 'Refunded'],
    filters: { searchTerm: req.query.searchTerm ?? '', status, paymentStatus, fromDate, toDate },
  });
}

router.get('/Booking', handleBookingsIndex);
router.get('/Booking/Index', handleBookingsIndex);

router.get('/Booking/Details/:id', (req, res) => {
  const id = Number(req.params.id);
  const booking = store.bookings.find(b => b.bookingId === id);
  if (!booking) {
    setFlash(req, 'error', 'Booking not found!');
    res.redirect('/Admin/Booking/Index');
    return;
  }

  const user = store.users.find(u => u.userId === booking.userId)!;
  const flight = store.flights.find(f => f.flightId === booking.flightId)!;
  const dep = store.airports.find(a => a.airportId === flight.departureAirportId)!;
  const arr = store.airports.find(a => a.airportId === flight.arrivalAirportId)!;
  const payment = store.payments.find(p => p.bookingId === booking.bookingId);
  const passengers = store.passengers
    .filter(p => p.bookingId === booking.bookingId)
    .map(p => {
      const sc = store.seatClasses.find(s => s.classId === p.classId);
      const ticket = store.tickets.find(t => t.passengerId === p.passengerId);
      return {
        fullName: p.fullName,
        passportNumber: p.passportNumber,
        age: p.age,
        seatClass: sc?.className ?? 'Not Assigned',
        seatNumber: ticket?.seatNum ?? null,
        ticketNumber: ticket ? `AF${String(ticket.ticketId).padStart(8, '0')}` : null,
      };
    });

  res.render('admin/booking/details', {
    layout: 'layouts/admin',
    title: 'Booking Details',
    model: {
      bookingId: booking.bookingId,
      pnr: formatPnr(booking.bookingId),
      bookingDate: booking.bookingDate,
      status: booking.status,
      totalPrice: booking.totalPrice,
      pointsUsed: booking.pointsUsed,
      discountApplied: booking.discountApplied,
      userFullName: `${user.fName} ${user.lName}`,
      userEmail: user.email,
      flightNumber: flight.flightNum,
      departureAirport: dep.name,
      arrivalAirport: arr.name,
      departureIata: dep.iataCode,
      arrivalIata: arr.iataCode,
      departureTime: flight.departureTime,
      arrivalTime: flight.arrivalTime,
      duration: formatDurationColon(flight.departureTime, flight.arrivalTime),
      availableSeats: flight.availableSeats,
      paymentStatus: payment?.payStatus ?? null,
      paymentMethod: payment?.payMethod ?? null,
      paymentDate: payment?.payDate ?? null,
      passengers,
    },
  });
});

function handleConfirmBooking(req: Request, res: Response) {
  const id = Number(req.params.id);
  const booking = store.bookings.find(b => b.bookingId === id);
  if (!booking) {
    setFlash(req, 'error', 'Booking not found!');
    res.redirect('/Admin/Booking/Index');
    return;
  }
  if (booking.status !== 'Pending') {
    setFlash(req, 'warning', `Booking is already ${booking.status}.`);
    res.redirect('/Admin/Booking/Index');
    return;
  }
  const payment = store.payments.find(p => p.bookingId === id);
  if (!payment || payment.payStatus !== 'Completed') {
    setFlash(req, 'error', 'Cannot confirm booking without completed payment.');
    res.redirect('/Admin/Booking/Index');
    return;
  }
  booking.status = 'Confirmed';
  setFlash(req, 'success', `Booking ${formatPnr(booking.bookingId)} has been confirmed successfully!`);
  res.redirect('/Admin/Booking/Index');
}
router.get('/Booking/Confirm/:id', handleConfirmBooking);
router.post('/Booking/Confirm/:id', handleConfirmBooking);

function handleCancelBooking(req: Request, res: Response) {
  const id = Number(req.params.id);
  const booking = store.bookings.find(b => b.bookingId === id);
  if (!booking) {
    setFlash(req, 'error', 'Booking not found!');
    res.redirect('/Admin/Booking/Index');
    return;
  }
  if (booking.status === 'Cancelled') {
    setFlash(req, 'warning', 'This booking is already cancelled.');
    res.redirect('/Admin/Booking/Index');
    return;
  }
  if (booking.status === 'Completed') {
    setFlash(req, 'error', 'Cannot cancel a completed booking.');
    res.redirect('/Admin/Booking/Index');
    return;
  }
  const flight = store.flights.find(f => f.flightId === booking.flightId);
  if (flight && flight.departureTime.getTime() < Date.now()) {
    setFlash(req, 'error', 'Cannot cancel a booking for a flight that has already departed.');
    res.redirect('/Admin/Booking/Index');
    return;
  }

  if (booking.pointsUsed > 0) {
    const reward = store.rewardAccounts.find(r => r.userId === booking.userId);
    if (reward) reward.pointsBalance += booking.pointsUsed;
  }
  const payment = store.payments.find(p => p.bookingId === id);
  if (payment && payment.payStatus === 'Completed') {
    payment.payStatus = 'Refunded';
    payment.payDate = new Date();
  }
  store.tickets = store.tickets.filter(t => t.bookingId !== id);
  booking.status = 'Cancelled';

  setFlash(req, 'success', `Booking ${formatPnr(booking.bookingId)} has been cancelled and refunded successfully!`);
  res.redirect('/Admin/Booking/Index');
}
router.get('/Booking/Cancel/:id', handleCancelBooking);
router.post('/Booking/Cancel/:id', handleCancelBooking);

router.get('/Booking/Delete/:id', (req, res) => {
  const id = Number(req.params.id);
  const booking = store.bookings.find(b => b.bookingId === id);
  if (!booking) {
    setFlash(req, 'error', 'Booking not found!');
    res.redirect('/Admin/Booking/Index');
    return;
  }
  const user = store.users.find(u => u.userId === booking.userId)!;
  const flight = store.flights.find(f => f.flightId === booking.flightId)!;
  const dep = store.airports.find(a => a.airportId === flight.departureAirportId)!;
  const arr = store.airports.find(a => a.airportId === flight.arrivalAirportId)!;

  res.render('admin/booking/delete', {
    layout: 'layouts/admin',
    title: 'Delete Booking',
    booking: {
      bookingId: booking.bookingId,
      pnr: formatPnr(booking.bookingId),
      passengerName: `${user.fName} ${user.lName}`,
      email: user.email,
      flightNumber: flight.flightNum,
      departureIata: dep.iataCode,
      arrivalIata: arr.iataCode,
      departureTime: flight.departureTime,
      bookingDate: booking.bookingDate,
      passengerCount: store.passengers.filter(p => p.bookingId === booking.bookingId).length,
      totalPrice: booking.totalPrice,
      status: booking.status,
    },
  });
});

router.post('/Booking/DeleteConfirmed', (req, res) => {
  const id = Number(req.body.id);
  const booking = store.bookings.find(b => b.bookingId === id);
  if (!booking) {
    setFlash(req, 'error', 'Booking not found!');
    res.redirect('/Admin/Booking/Index');
    return;
  }
  const pnr = formatPnr(booking.bookingId);
  store.payments = store.payments.filter(p => p.bookingId !== id);
  store.tickets = store.tickets.filter(t => t.bookingId !== id);
  store.passengers = store.passengers.filter(p => p.bookingId !== id);
  store.bookings = store.bookings.filter(b => b.bookingId !== id);

  setFlash(req, 'success', `Booking ${pnr} has been deleted permanently! 🗑️`);
  res.redirect('/Admin/Booking/Index');
});

// ==================== PAYMENTS ====================
function handlePaymentsIndex(req: Request, res: Response) {
  const searchTerm = typeof req.query.searchTerm === 'string' ? req.query.searchTerm.trim().toLowerCase() : '';
  const status = typeof req.query.status === 'string' ? req.query.status.trim() : '';
  const paymentMethod = typeof req.query.paymentMethod === 'string' ? req.query.paymentMethod.trim() : '';
  const fromDate = typeof req.query.fromDate === 'string' ? req.query.fromDate.trim() : '';
  const toDate = typeof req.query.toDate === 'string' ? req.query.toDate.trim() : '';

  let list = store.payments.map(p => {
    const booking = store.bookings.find(b => b.bookingId === p.bookingId)!;
    const user = store.users.find(u => u.userId === booking.userId)!;
    const flight = store.flights.find(f => f.flightId === booking.flightId)!;
    return {
      payId: p.payId,
      transactionRef: p.transactionRef,
      bookingId: p.bookingId,
      pnr: formatPnr(p.bookingId),
      passengerName: `${user.fName} ${user.lName}`,
      email: user.email,
      flightNumber: flight.flightNum,
      amount: p.amount,
      payMethod: p.payMethod,
      payStatus: p.payStatus,
      payDate: p.payDate,
    };
  });

  if (searchTerm) {
    list = list.filter(
      p =>
        p.transactionRef.toLowerCase().includes(searchTerm) ||
        p.passengerName.toLowerCase().includes(searchTerm) ||
        p.email.toLowerCase().includes(searchTerm) ||
        p.flightNumber.toLowerCase().includes(searchTerm) ||
        p.pnr.toLowerCase().includes(searchTerm)
    );
  }
  if (status) list = list.filter(p => p.payStatus === status);
  if (paymentMethod) list = list.filter(p => p.payMethod === paymentMethod);
  if (fromDate) list = list.filter(p => formatDateInput(p.payDate) >= fromDate);
  if (toDate) list = list.filter(p => formatDateInput(p.payDate) <= toDate);

  list.sort((a, b) => b.payDate.getTime() - a.payDate.getTime());

  res.render('admin/payment/index', {
    layout: 'layouts/admin',
    title: 'Payments Management',
    payments: list,
    statuses: ['Pending', 'Completed', 'Failed', 'Refunded'],
    paymentMethods: ['CreditCard', 'DebitCard', 'PayPal', 'RewardPoints'],
    filters: { searchTerm: req.query.searchTerm ?? '', status, paymentMethod, fromDate, toDate },
  });
}

router.get('/Payment', handlePaymentsIndex);
router.get('/Payment/Index', handlePaymentsIndex);

router.get('/Payment/Details/:id', (req, res) => {
  const id = Number(req.params.id);
  const payment = store.payments.find(p => p.payId === id);
  if (!payment) {
    setFlash(req, 'error', 'Payment not found!');
    res.redirect('/Admin/Payment/Index');
    return;
  }

  const booking = store.bookings.find(b => b.bookingId === payment.bookingId)!;
  const user = store.users.find(u => u.userId === booking.userId)!;
  const flight = store.flights.find(f => f.flightId === booking.flightId)!;
  const dep = store.airports.find(a => a.airportId === flight.departureAirportId)!;
  const arr = store.airports.find(a => a.airportId === flight.arrivalAirportId)!;
  const passengers = store.passengers.filter(p => p.bookingId === booking.bookingId);

  res.render('admin/payment/details', {
    layout: 'layouts/admin',
    title: 'Payment Details',
    model: {
      payId: payment.payId,
      transactionRef: payment.transactionRef,
      bookingId: payment.bookingId,
      pnr: formatPnr(payment.bookingId),
      passengerName: `${user.fName} ${user.lName}`,
      email: user.email,
      flightNumber: flight.flightNum,
      departureIata: dep.iataCode,
      arrivalIata: arr.iataCode,
      departureTime: flight.departureTime,
      amount: payment.amount,
      payMethod: payment.payMethod,
      payStatus: payment.payStatus,
      payDate: payment.payDate,
      bookingStatus: booking.status,
      passengerCount: passengers.length,
      passengerNames: passengers.map(p => p.fullName),
    },
  });
});

function handleMarkAsPaid(req: Request, res: Response) {
  const id = Number(req.params.id);
  const payment = store.payments.find(p => p.payId === id);
  if (!payment) {
    setFlash(req, 'error', 'Payment not found!');
    res.redirect('/Admin/Payment/Index');
    return;
  }
  if (payment.payStatus === 'Completed') {
    setFlash(req, 'warning', 'This payment is already completed!');
    res.redirect('/Admin/Payment/Index');
    return;
  }
  payment.payStatus = 'Completed';
  payment.payDate = new Date();
  const booking = store.bookings.find(b => b.bookingId === payment.bookingId);
  if (booking && booking.status === 'Pending') {
    booking.status = 'Confirmed';
  }
  setFlash(req, 'success', `Payment ${payment.transactionRef} has been marked as paid!`);
  res.redirect('/Admin/Payment/Index');
}
router.get('/Payment/MarkAsPaid/:id', handleMarkAsPaid);
router.post('/Payment/MarkAsPaid/:id', handleMarkAsPaid);

function handleRefundPayment(req: Request, res: Response) {
  const id = Number(req.params.id);
  const payment = store.payments.find(p => p.payId === id);
  if (!payment) {
    setFlash(req, 'error', 'Payment not found!');
    res.redirect('/Admin/Payment/Index');
    return;
  }
  if (payment.payStatus !== 'Completed') {
    setFlash(req, 'warning', 'Only completed payments can be refunded!');
    res.redirect('/Admin/Payment/Index');
    return;
  }
  const booking = store.bookings.find(b => b.bookingId === payment.bookingId);
  if (booking && booking.status === 'Cancelled') {
    setFlash(req, 'warning', 'This payment is already refunded!');
    res.redirect('/Admin/Payment/Index');
    return;
  }
  payment.payStatus = 'Refunded';
  payment.payDate = new Date();
  if (booking) booking.status = 'Cancelled';
  setFlash(req, 'success', `Payment ${payment.transactionRef} has been refunded successfully!`);
  res.redirect('/Admin/Payment/Index');
}
router.get('/Payment/Refund/:id', handleRefundPayment);
router.post('/Payment/Refund/:id', handleRefundPayment);

router.get('/Payment/Delete/:id', (req, res) => {
  const id = Number(req.params.id);
  const payment = store.payments.find(p => p.payId === id);
  if (!payment) {
    setFlash(req, 'error', 'Payment not found!');
    res.redirect('/Admin/Payment/Index');
    return;
  }
  const booking = store.bookings.find(b => b.bookingId === payment.bookingId)!;
  const user = store.users.find(u => u.userId === booking.userId)!;
  const flight = store.flights.find(f => f.flightId === booking.flightId)!;

  res.render('admin/payment/delete', {
    layout: 'layouts/admin',
    title: 'Delete Payment',
    payment: {
      payId: payment.payId,
      transactionRef: payment.transactionRef,
      pnr: formatPnr(payment.bookingId),
      passengerName: `${user.fName} ${user.lName}`,
      flightNumber: flight.flightNum,
      amount: payment.amount,
      payMethod: payment.payMethod,
      payStatus: payment.payStatus,
      payDate: payment.payDate,
    },
  });
});

router.post('/Payment/DeleteConfirmed', (req, res) => {
  const id = Number(req.body.id);
  const payment = store.payments.find(p => p.payId === id);
  if (!payment) {
    setFlash(req, 'error', 'Payment not found!');
    res.redirect('/Admin/Payment/Index');
    return;
  }
  const ref = payment.transactionRef;
  store.payments = store.payments.filter(p => p.payId !== id);
  setFlash(req, 'success', `Payment ${ref} has been deleted successfully! 🗑️`);
  res.redirect('/Admin/Payment/Index');
});

// ==================== USERS ====================
function buildUserListVM(u: typeof store.users[number]) {
  const admin = store.admins.find(a => a.userId === u.userId);
  const reward = store.rewardAccounts.find(r => r.userId === u.userId);
  const userBookings = store.bookings.filter(b => b.userId === u.userId);
  const isLockedOut = u.lockoutEnd !== null && u.lockoutEnd.getTime() > Date.now();
  const status = isLockedOut ? 'Locked' : !u.emailConfirmed ? 'Unverified' : 'Active';
  const statusColor = status === 'Active' ? 'success' : status === 'Locked' ? 'danger' : 'warning';

  return {
    userId: u.userId,
    fName: u.fName,
    lName: u.lName,
    fullName: `${u.fName} ${u.lName}`,
    email: u.email,
    createdDay: u.createdDay,
    createdMonth: u.createdMonth,
    createdYear: u.createdYear,
    joinedDate: `${u.createdDay}/${u.createdMonth}/${u.createdYear}`,
    accountAge: computeAccountAge(u.createdDay, u.createdMonth, u.createdYear),
    emailConfirmed: u.emailConfirmed,
    otpVerified: u.otpVerified,
    isAdmin: Boolean(admin),
    adminLevel: admin?.adminLevel ?? null,
    status,
    statusColor,
    isLockedOut,
    lockoutEnd: u.lockoutEnd,
    lastLoginDate: u.lastLoginDate,
    accessFailedCount: u.accessFailedCount,
    rewardPoints: reward?.pointsBalance ?? 0,
    totalBookings: userBookings.length,
    totalSpent: userBookings.filter(b => b.status !== 'Cancelled').reduce((s, b) => s + b.totalPrice, 0),
  };
}

function handleUsersIndex(req: Request, res: Response) {
  const searchTerm = typeof req.query.searchTerm === 'string' ? req.query.searchTerm.trim().toLowerCase() : '';
  const status = typeof req.query.status === 'string' ? req.query.status.trim() : '';
  const isAdminParam = typeof req.query.isAdmin === 'string' ? req.query.isAdmin.trim() : '';
  const sortBy = typeof req.query.sortBy === 'string' ? req.query.sortBy : 'joined';

  let list = store.users.map(buildUserListVM);

  if (searchTerm) {
    list = list.filter(u => u.fullName.toLowerCase().includes(searchTerm) || u.email.toLowerCase().includes(searchTerm));
  }
  if (status) {
    list = list.filter(u => u.status === status);
  }
  if (isAdminParam === 'true') list = list.filter(u => u.isAdmin);
  else if (isAdminParam === 'false') list = list.filter(u => !u.isAdmin);

  if (sortBy === 'name') list.sort((a, b) => a.fullName.localeCompare(b.fullName));
  else if (sortBy === 'email') list.sort((a, b) => a.email.localeCompare(b.email));
  else if (sortBy === 'bookings') list.sort((a, b) => b.totalBookings - a.totalBookings);
  else if (sortBy === 'points') list.sort((a, b) => b.rewardPoints - a.rewardPoints);
  else list.sort((a, b) => b.createdYear - a.createdYear || b.createdMonth - a.createdMonth || b.createdDay - a.createdDay);

  res.render('admin/user/index', {
    layout: 'layouts/admin',
    title: 'Users Management',
    users: list,
    statuses: ['Active', 'Locked', 'Unverified'],
    filters: { searchTerm: req.query.searchTerm ?? '', status, isAdmin: isAdminParam, sortBy },
  });
}

router.get('/User', handleUsersIndex);
router.get('/User/Index', handleUsersIndex);

router.get('/User/Details/:id', (req, res) => {
  const id = Number(req.params.id);
  const user = store.users.find(u => u.userId === id);
  if (!user) {
    setFlash(req, 'error', 'User not found!');
    res.redirect('/Admin/User/Index');
    return;
  }

  const vm = buildUserListVM(user);
  const recentBookings = store.bookings
    .filter(b => b.userId === id)
    .sort((a, b) => b.bookingDate.getTime() - a.bookingDate.getTime())
    .slice(0, 5)
    .map(b => {
      const flight = store.flights.find(f => f.flightId === b.flightId)!;
      const dep = store.airports.find(a => a.airportId === flight.departureAirportId)!;
      const arr = store.airports.find(a => a.airportId === flight.arrivalAirportId)!;
      return {
        bookingId: b.bookingId,
        pnr: formatPnr(b.bookingId),
        flightNumber: flight.flightNum,
        departureIata: dep.iataCode,
        arrivalIata: arr.iataCode,
        departureTime: flight.departureTime,
        bookingDate: b.bookingDate,
        totalPrice: b.totalPrice,
        status: b.status,
      };
    });

  res.render('admin/user/details', {
    layout: 'layouts/admin',
    title: 'User Details',
    model: { ...vm, recentBookings },
  });
});

router.get('/User/Block/:id', (req, res) => {
  const id = Number(req.params.id);
  const minutes = Number(req.query.minutes) || 15;
  const user = store.users.find(u => u.userId === id);
  if (!user) {
    setFlash(req, 'error', 'User not found!');
    res.redirect('/Admin/User/Index');
    return;
  }
  if (store.admins.some(a => a.userId === id)) {
    setFlash(req, 'error', 'Cannot block an admin user!');
    res.redirect('/Admin/User/Index');
    return;
  }
  user.lockoutEnd = new Date(Date.now() + minutes * 60 * 1000);
  user.accessFailedCount = 5;
  setFlash(req, 'success', `User ${user.fName} ${user.lName} has been blocked for ${minutes} minutes!`);
  res.redirect('/Admin/User/Index');
});

router.get('/User/Unblock/:id', (req, res) => {
  const id = Number(req.params.id);
  const user = store.users.find(u => u.userId === id);
  if (!user) {
    setFlash(req, 'error', 'User not found!');
    res.redirect('/Admin/User/Index');
    return;
  }
  user.lockoutEnd = null;
  user.accessFailedCount = 0;
  setFlash(req, 'success', `User ${user.fName} ${user.lName} has been unblocked successfully!`);
  res.redirect('/Admin/User/Index');
});

router.get('/User/MakeAdmin/:id', (req, res) => {
  const id = Number(req.params.id);
  const user = store.users.find(u => u.userId === id);
  if (!user) {
    setFlash(req, 'error', 'User not found!');
    res.redirect('/Admin/User/Index');
    return;
  }
  if (store.admins.some(a => a.userId === id)) {
    setFlash(req, 'warning', 'User is already an admin!');
    res.redirect('/Admin/User/Index');
    return;
  }
  store.admins.push({
    adminId: store.nextId('admin'),
    userId: id,
    adminLevel: 'Admin',
    permissions: 'Read,Write',
  });
  setFlash(req, 'success', `User ${user.fName} ${user.lName} has been promoted to Admin!`);
  res.redirect('/Admin/User/Index');
});

router.get('/User/RemoveAdmin/:id', (req, res) => {
  const id = Number(req.params.id);
  const admin = store.admins.find(a => a.userId === id);
  if (!admin) {
    setFlash(req, 'error', 'User is not an admin!');
    res.redirect('/Admin/User/Index');
    return;
  }
  const superAdminCount = store.admins.filter(a => a.adminLevel === 'SuperAdmin').length;
  if (admin.adminLevel === 'SuperAdmin' && superAdminCount <= 1) {
    setFlash(req, 'error', 'Cannot remove the last SuperAdmin!');
    res.redirect('/Admin/User/Index');
    return;
  }
  store.admins = store.admins.filter(a => a.userId !== id);
  const user = store.users.find(u => u.userId === id);
  setFlash(req, 'success', `Admin privileges removed from ${user?.fName ?? ''} ${user?.lName ?? ''}!`);
  res.redirect('/Admin/User/Index');
});

router.get('/User/Delete/:id', (req, res) => {
  const id = Number(req.params.id);
  const user = store.users.find(u => u.userId === id);
  if (!user) {
    setFlash(req, 'error', 'User not found!');
    res.redirect('/Admin/User/Index');
    return;
  }
  if (store.admins.some(a => a.userId === id)) {
    setFlash(req, 'error', 'Cannot delete an admin user!');
    res.redirect('/Admin/User/Index');
    return;
  }
  res.render('admin/user/delete', {
    layout: 'layouts/admin',
    title: 'Delete User',
    user: buildUserListVM(user),
  });
});

router.post('/User/DeleteConfirmed', (req, res) => {
  const id = Number(req.body.id);
  const user = store.users.find(u => u.userId === id);
  if (!user) {
    setFlash(req, 'error', 'User not found!');
    res.redirect('/Admin/User/Index');
    return;
  }
  if (store.admins.some(a => a.userId === id)) {
    setFlash(req, 'error', 'Cannot delete an admin user!');
    res.redirect('/Admin/User/Index');
    return;
  }
  const bookingIds = new Set(store.bookings.filter(b => b.userId === id).map(b => b.bookingId));
  store.payments = store.payments.filter(p => !bookingIds.has(p.bookingId));
  store.tickets = store.tickets.filter(t => !bookingIds.has(t.bookingId));
  store.passengers = store.passengers.filter(p => !bookingIds.has(p.bookingId));
  store.bookings = store.bookings.filter(b => b.userId !== id);

  const reward = store.rewardAccounts.find(r => r.userId === id);
  if (reward) {
    store.pointsTransactions = store.pointsTransactions.filter(t => t.accountId !== reward.accountId);
    store.rewardAccounts = store.rewardAccounts.filter(r => r.userId !== id);
  }

  store.users = store.users.filter(u => u.userId !== id);
  setFlash(req, 'success', `User ${user.fName} ${user.lName} has been deleted successfully! 🗑️`);
  res.redirect('/Admin/User/Index');
});

export default router;
