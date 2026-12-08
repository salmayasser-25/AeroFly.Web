import { Request, Response, NextFunction } from 'express';
import * as helpers from './helpers.js';

export interface SessionUser {
  userId: number;
  email: string;
  fName: string;
  lName: string;
  fullName: string;
  role: 'Admin' | 'User';
}

export interface FlashMessages {
  success?: string;
  error?: string;
  warning?: string;
  info?: string;
  successMessage?: string;
  infoMessage?: string;
}

declare module 'express-session' {
  interface SessionData {
    user?: SessionUser;
    flash?: FlashMessages;
  }
}

export function setFlash(req: Request, key: keyof FlashMessages, message: string): void {
  if (!req.session.flash) {
    req.session.flash = {};
  }
  req.session.flash[key] = message;
}

export function attachLocals(req: Request, res: Response, next: NextFunction): void {
  res.locals.currentUser = req.session.user ?? null;
  res.locals.flash = req.session.flash ?? {};
  req.session.flash = {};
  res.locals.helpers = helpers;
  res.locals.query = req.query;
  res.locals.currentPath = req.path;
  next();
}

export function requireAuth(req: Request, res: Response, next: NextFunction): void {
  if (!req.session.user) {
    const returnUrl = encodeURIComponent(req.originalUrl);
    res.redirect(`/Identity/Account/Login?returnUrl=${returnUrl}`);
    return;
  }
  next();
}

export function requireAdmin(req: Request, res: Response, next: NextFunction): void {
  if (!req.session.user) {
    const returnUrl = encodeURIComponent(req.originalUrl);
    res.redirect(`/Identity/Account/Login?returnUrl=${returnUrl}`);
    return;
  }
  if (req.session.user.role !== 'Admin') {
    res.status(403).render('identity/access-denied', {
      title: 'Access Denied',
      layout: 'layouts/main',
    });
    return;
  }
  next();
}
