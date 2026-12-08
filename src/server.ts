import express from 'express';
import session from 'express-session';
import cookieParser from 'cookie-parser';
import path from 'path';
import ejs from 'ejs';
import { fileURLToPath } from 'url';
import { attachLocals } from './middleware.js';
import userRoutes from './routes/user.js';
import identityRoutes from './routes/identity.js';
import adminRoutes from './routes/admin.js';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const rootDir = path.resolve(__dirname, '..');

const app = express();
const PORT = Number(process.env.PORT) || 3000;

// View engine setup with layout support
app.set('view engine', 'ejs');
app.set('views', path.join(rootDir, 'views'));

// Custom lightweight layout wrapper around res.render
app.use((req, res, next) => {
  const origRender = res.render.bind(res);
  res.render = ((view: string, options?: any, callback?: any) => {
    const opts = typeof options === 'object' && options !== null ? { ...options } : {};
    const layoutName = opts.layout;
    if (!layoutName) {
      return origRender(view, opts, callback);
    }

    const viewPath = path.join(rootDir, 'views', `${view}.ejs`);
    const layoutPath = path.join(rootDir, 'views', `${layoutName}.ejs`);
    const renderData = { ...res.locals, ...opts };

    ejs.renderFile(viewPath, renderData, (err, bodyHtml) => {
      if (err) {
        if (callback) return callback(err);
        return next(err);
      }
      ejs.renderFile(layoutPath, { ...renderData, body: bodyHtml }, (layoutErr, fullHtml) => {
        if (layoutErr) {
          if (callback) return callback(layoutErr);
          return next(layoutErr);
        }
        if (callback) return callback(null, fullHtml);
        res.send(fullHtml);
      });
    });
  }) as any;
  next();
});

app.use(express.urlencoded({ extended: true }));
app.use(express.json());
app.use(cookieParser());
app.use(
  session({
    name: 'AeroFly.Auth',
    secret: process.env.SESSION_SECRET || 'aerofly-dev-session-secret',
    resave: false,
    saveUninitialized: false,
    cookie: {
      httpOnly: true,
      sameSite: 'lax',
      maxAge: 8 * 60 * 60 * 1000,
    },
  })
);

app.use(express.static(path.join(rootDir, 'public')));
app.use(attachLocals);

// Area routes
app.use('/Identity/Account', identityRoutes);
app.use('/Account', identityRoutes);
app.use('/Admin', adminRoutes);
app.use('/User', userRoutes);
app.use('/', userRoutes);

// 404 fallback
app.use((req, res) => {
  res.status(404).render('shared/error', {
    layout: 'layouts/user',
    title: 'Page Not Found',
    message: 'The page you requested could not be found.',
  });
});

app.listen(PORT, '0.0.0.0', () => {
  console.log(`AeroFly server running on http://0.0.0.0:${PORT}`);
});
