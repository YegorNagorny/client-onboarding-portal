// Centralised runtime configuration for the SPA.
//
// VITE_API_BASE_URL must be set at build time (e.g. in `.env.production`,
// `.env.local`, or via the host environment for `vite build`). If absent, we
// fall back to the local dev backend so `npm run dev` keeps working out of the
// box. Trailing slashes are trimmed so callers can safely concatenate paths
// starting with '/'.
const rawBaseUrl =
    (import.meta.env.VITE_API_BASE_URL as string | undefined) ??
    'http://localhost:5000';

export const API_BASE_URL = rawBaseUrl.replace(/\/+$/, '');
