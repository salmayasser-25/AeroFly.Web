import { Router } from 'express';
import { store, User } from '../store.js';
import { emailService } from '../services.js';
import { hashPassword, generateToken, generateOtp } from '../helpers.js';
import { setFlash, requireAuth } from '../middleware.js';

const router = Router();

function isLockedOut(user: User): boolean {
  return user.lockoutEnd !== null && user.lockoutEnd.getTime() > Date.now();
}

function renderWithLayout(res: any, view: string, data: Record<string, unknown>) {
  res.render(view, { layout: 'layouts/main', ...data });
}

// LOGIN
router.get('/Login', (req, res) => {
  renderWithLayout(res, 'identity/login', {
    title: 'Sign In',
    errors: [],
    fieldErrors: {},
    form: { email: '', rememberMe: false },
    returnUrl: typeof req.query.returnUrl === 'string' ? req.query.returnUrl : '',
  });
});

router.post('/Login', async (req, res) => {
  const email = String(req.body.Email ?? req.body.email ?? '').trim();
  const password = String(req.body.Password ?? req.body.password ?? '');
  const rememberMe = Boolean(req.body.RememberMe ?? req.body.rememberMe);
  const returnUrl = String(req.body.returnUrl ?? req.query.returnUrl ?? '').trim();

  const fieldErrors: Record<string, string> = {};
  if (!email) fieldErrors.Email = 'Email is required.';
  if (!password) fieldErrors.Password = 'Password is required.';

  if (Object.keys(fieldErrors).length > 0) {
    renderWithLayout(res, 'identity/login', {
      title: 'Sign In',
      errors: [],
      fieldErrors,
      form: { email, rememberMe },
      returnUrl,
    });
    return;
  }

  const user = store.users.find(u => u.email.toLowerCase() === email.toLowerCase());
  if (!user) {
    renderWithLayout(res, 'identity/login', {
      title: 'Sign In',
      errors: ['Invalid email or password.'],
      fieldErrors: {},
      form: { email, rememberMe },
      returnUrl,
    });
    return;
  }

  if (isLockedOut(user)) {
    const timeStr = user.lockoutEnd!.toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit' });
    renderWithLayout(res, 'identity/login', {
      title: 'Sign In',
      errors: [`Account is locked. Please try again after ${timeStr}.`],
      fieldErrors: {},
      form: { email, rememberMe },
      returnUrl,
    });
    return;
  }

  if (user.password !== hashPassword(password)) {
    user.accessFailedCount += 1;
    if (user.accessFailedCount >= 5) {
      user.lockoutEnd = new Date(Date.now() + 15 * 60 * 1000);
    }
    const remaining = Math.max(0, 5 - user.accessFailedCount);
    renderWithLayout(res, 'identity/login', {
      title: 'Sign In',
      errors: [`Invalid password. ${remaining} attempts remaining.`],
      fieldErrors: {},
      form: { email, rememberMe },
      returnUrl,
    });
    return;
  }

  user.accessFailedCount = 0;
  user.lockoutEnd = null;
  user.lastLoginDate = new Date();

  if (!user.emailConfirmed) {
    renderWithLayout(res, 'identity/login', {
      title: 'Sign In',
      errors: ['Please confirm your email address first.'],
      fieldErrors: {},
      form: { email, rememberMe },
      returnUrl,
    });
    return;
  }

  if (!user.otpVerified) {
    renderWithLayout(res, 'identity/login', {
      title: 'Sign In',
      errors: ['Please complete OTP verification first.'],
      fieldErrors: {},
      form: { email, rememberMe },
      returnUrl,
    });
    return;
  }

  const adminRecord = store.admins.find(a => a.userId === user.userId);
  const role: 'Admin' | 'User' = adminRecord ? 'Admin' : 'User';

  req.session.user = {
    userId: user.userId,
    email: user.email,
    fName: user.fName,
    lName: user.lName,
    fullName: `${user.fName} ${user.lName}`,
    role,
  };

  if (rememberMe && req.session.cookie) {
    req.session.cookie.maxAge = 30 * 24 * 60 * 60 * 1000;
  }

  if (returnUrl && returnUrl.startsWith('/')) {
    res.redirect(returnUrl);
    return;
  }

  if (role === 'Admin') {
    res.redirect('/Admin/Dashboard/Index');
  } else {
    res.redirect('/User/Home/Index');
  }
});

// REGISTER
router.get('/Register', (req, res) => {
  renderWithLayout(res, 'identity/register', {
    title: 'Join AeroFly+',
    errors: [],
    fieldErrors: {},
    form: { fName: '', lName: '', email: '' },
  });
});

router.post('/Register', async (req, res) => {
  const fName = String(req.body.FName ?? req.body.fName ?? '').trim();
  const lName = String(req.body.LName ?? req.body.lName ?? '').trim();
  const email = String(req.body.Email ?? req.body.email ?? '').trim();
  const password = String(req.body.Password ?? req.body.password ?? '');

  const fieldErrors: Record<string, string> = {};
  if (!fName) fieldErrors.FName = 'First name is required.';
  if (!lName) fieldErrors.LName = 'Last name is required.';
  if (!email || !email.includes('@')) fieldErrors.Email = 'Valid email is required.';
  if (!password || password.length < 6) fieldErrors.Password = 'Password must be at least 6 characters.';

  const exists = store.users.some(u => u.email.toLowerCase() === email.toLowerCase());
  if (exists) {
    fieldErrors.Email = 'This email is already registered.';
  }

  if (Object.keys(fieldErrors).length > 0) {
    renderWithLayout(res, 'identity/register', {
      title: 'Join AeroFly+',
      errors: [],
      fieldErrors,
      form: { fName, lName, email },
    });
    return;
  }

  const now = new Date();
  const token = generateToken();
  const newUser: User = {
    userId: store.nextId('user'),
    fName,
    lName,
    email,
    password: hashPassword(password),
    createdDay: now.getDate(),
    createdMonth: now.getMonth() + 1,
    createdYear: now.getFullYear(),
    emailConfirmed: false,
    emailConfirmToken: token,
    emailConfirmTokenExpiry: new Date(Date.now() + 24 * 60 * 60 * 1000),
    otpCode: null,
    otpExpiry: null,
    otpVerified: false,
    resetPasswordToken: null,
    resetPasswordTokenExpiry: null,
    accessFailedCount: 0,
    lockoutEnd: null,
    lastLoginDate: null,
  };
  store.users.push(newUser);
  store.rewardAccounts.push({
    accountId: store.nextId('rewardAccount'),
    userId: newUser.userId,
    pointsBalance: 0,
  });

  const confirmLink = `/Identity/Account/ConfirmEmail?token=${encodeURIComponent(token)}&email=${encodeURIComponent(newUser.email)}`;
  await emailService.sendConfirmationEmail(newUser.email, `${newUser.fName} ${newUser.lName}`, confirmLink);

  setFlash(req, 'successMessage', `Account created! Confirm your email to continue: ${confirmLink}`);
  res.redirect('/Identity/Account/Login');
});

// CONFIRM EMAIL
router.get('/ConfirmEmail', async (req, res) => {
  const token = String(req.query.token ?? '');
  const email = String(req.query.email ?? '');
  const user = store.users.find(u => u.email.toLowerCase() === email.toLowerCase());

  if (!user || user.emailConfirmToken !== token || !user.emailConfirmTokenExpiry || user.emailConfirmTokenExpiry.getTime() < Date.now()) {
    renderWithLayout(res, 'identity/confirm-email', {
      title: 'Confirm Email',
      email,
      isSuccess: false,
      message: 'Invalid or expired confirmation link.',
    });
    return;
  }

  if (user.emailConfirmed) {
    renderWithLayout(res, 'identity/confirm-email', {
      title: 'Confirm Email',
      email,
      isSuccess: true,
      message: 'Your email is already confirmed.',
    });
    return;
  }

  user.emailConfirmed = true;
  user.emailConfirmToken = null;
  user.emailConfirmTokenExpiry = null;

  const otp = generateOtp();
  user.otpCode = otp;
  user.otpExpiry = new Date(Date.now() + 10 * 60 * 1000);
  user.otpVerified = false;

  await emailService.sendOtpEmail(user.email, `${user.fName} ${user.lName}`, otp);

  setFlash(req, 'infoMessage', `Email confirmed! Your verification OTP code is: ${otp}`);
  res.redirect(`/Identity/Account/ValidateOtp?email=${encodeURIComponent(email)}`);
});

// VALIDATE OTP
router.get('/ValidateOtp', (req, res) => {
  const email = String(req.query.email ?? '');
  renderWithLayout(res, 'identity/validate-otp', {
    title: 'OTP Verification',
    email,
    errors: [],
    fieldErrors: {},
  });
});

router.post('/ValidateOtp', (req, res) => {
  const email = String(req.body.Email ?? req.body.email ?? '').trim();
  const otpCode = String(req.body.OtpCode ?? req.body.otpCode ?? '').trim();

  const user = store.users.find(u => u.email.toLowerCase() === email.toLowerCase());
  if (!user || user.otpCode !== otpCode || !user.otpExpiry || user.otpExpiry.getTime() < Date.now()) {
    renderWithLayout(res, 'identity/validate-otp', {
      title: 'OTP Verification',
      email,
      errors: [],
      fieldErrors: { OtpCode: 'Invalid or expired OTP code.' },
    });
    return;
  }

  user.otpVerified = true;
  user.otpCode = null;
  user.otpExpiry = null;

  setFlash(req, 'successMessage', 'Verification successful! You can now log in.');
  res.redirect('/Identity/Account/Login');
});

// RESEND OTP
router.post('/ResendOtp', async (req, res) => {
  const email = String(req.body.email ?? req.body.Email ?? '').trim();
  const user = store.users.find(u => u.email.toLowerCase() === email.toLowerCase());
  if (user && user.emailConfirmed) {
    const otp = generateOtp();
    user.otpCode = otp;
    user.otpExpiry = new Date(Date.now() + 10 * 60 * 1000);
    await emailService.sendOtpEmail(user.email, `${user.fName} ${user.lName}`, otp);
    setFlash(req, 'infoMessage', `OTP code resent: ${otp}`);
  } else {
    setFlash(req, 'infoMessage', 'OTP code resent to your email.');
  }
  res.redirect(`/Identity/Account/ValidateOtp?email=${encodeURIComponent(email)}`);
});

// FORGOT PASSWORD
router.get('/ForgotPassword', (req, res) => {
  renderWithLayout(res, 'identity/forgot-password', {
    title: 'Forgot Password',
    errors: [],
    fieldErrors: {},
    form: { email: '' },
  });
});

router.post('/ForgotPassword', async (req, res) => {
  const email = String(req.body.Email ?? req.body.email ?? '').trim();
  if (!email) {
    renderWithLayout(res, 'identity/forgot-password', {
      title: 'Forgot Password',
      errors: [],
      fieldErrors: { Email: 'Email is required.' },
      form: { email },
    });
    return;
  }

  const user = store.users.find(u => u.email.toLowerCase() === email.toLowerCase());
  if (user && user.emailConfirmed) {
    const token = generateToken();
    user.resetPasswordToken = token;
    user.resetPasswordTokenExpiry = new Date(Date.now() + 60 * 60 * 1000);
    const resetLink = `/Identity/Account/ResetPassword?token=${encodeURIComponent(token)}&email=${encodeURIComponent(user.email)}`;
    await emailService.sendResetPasswordEmail(user.email, `${user.fName} ${user.lName}`, resetLink);
    setFlash(req, 'successMessage', `Password reset link generated: ${resetLink}`);
  } else {
    setFlash(req, 'successMessage', 'If this email is registered, you will receive a password reset link.');
  }
  res.redirect('/Identity/Account/Login');
});

// RESET PASSWORD
router.get('/ResetPassword', (req, res) => {
  renderWithLayout(res, 'identity/reset-password', {
    title: 'Reset Password',
    token: String(req.query.token ?? ''),
    email: String(req.query.email ?? ''),
    errors: [],
    fieldErrors: {},
  });
});

router.post('/ResetPassword', (req, res) => {
  const token = String(req.body.Token ?? req.body.token ?? '');
  const email = String(req.body.Email ?? req.body.email ?? '');
  const newPassword = String(req.body.NewPassword ?? req.body.newPassword ?? '');
  const confirmPassword = String(req.body.ConfirmPassword ?? req.body.confirmPassword ?? '');

  const fieldErrors: Record<string, string> = {};
  if (!newPassword || newPassword.length < 6) fieldErrors.NewPassword = 'Password must be at least 6 characters.';
  if (newPassword !== confirmPassword) fieldErrors.ConfirmPassword = 'Passwords do not match.';

  if (Object.keys(fieldErrors).length > 0) {
    renderWithLayout(res, 'identity/reset-password', {
      title: 'Reset Password',
      token,
      email,
      errors: [],
      fieldErrors,
    });
    return;
  }

  const user = store.users.find(u => u.email.toLowerCase() === email.toLowerCase());
  if (!user || user.resetPasswordToken !== token || !user.resetPasswordTokenExpiry || user.resetPasswordTokenExpiry.getTime() < Date.now()) {
    renderWithLayout(res, 'identity/reset-password', {
      title: 'Reset Password',
      token,
      email,
      errors: ['Invalid or expired reset link.'],
      fieldErrors: {},
    });
    return;
  }

  user.password = hashPassword(newPassword);
  user.resetPasswordToken = null;
  user.resetPasswordTokenExpiry = null;

  setFlash(req, 'successMessage', 'Password changed successfully! You can now log in.');
  res.redirect('/Identity/Account/Login');
});

// LOGOUT (both POST and GET supported for _Layout and _AdminLayout)
router.post('/Logout', (req, res) => {
  req.session.destroy(() => {
    res.redirect('/Identity/Account/Login');
  });
});

router.get('/Logout', (req, res) => {
  req.session.destroy(() => {
    res.redirect('/Identity/Account/Login');
  });
});

// ACCESS DENIED
router.get('/AccessDenied', (req, res) => {
  res.status(403);
  renderWithLayout(res, 'identity/access-denied', { title: 'Access Denied' });
});

// PROFILE
router.get('/Profile', requireAuth, (req, res) => {
  const user = store.users.find(u => u.userId === req.session.user!.userId);
  const reward = store.rewardAccounts.find(r => r.userId === req.session.user!.userId);
  const bookingsCount = store.bookings.filter(b => b.userId === req.session.user!.userId).length;
  res.render('identity/profile', {
    layout: 'layouts/user',
    title: 'My Profile',
    user,
    pointsBalance: reward?.pointsBalance ?? 0,
    bookingsCount,
  });
});

export default router;
