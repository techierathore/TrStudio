# TrStudioUI/Pages/Auth

OWNED BY: cluster D (identity). Login, register, forgot-password pages calling
`ApiRoutes.Auth` on TrStudioApi (passwords RSA-encrypted client-side per the AppManager
handshake). Other clusters must not add files here.

Screen text rule (owner run 22 Nov 2026): these cards say nothing about how sign-in works inside
(no AppManager, userId, licence or setup-gate wording). The sign-in card holds the logo and title,
Email, Password with "Forgot password?", Remember me, Sign in, one divider and "New to TrStudio?
Create an account". Only the error-state notices (sign-in settings, sign-in service, "Please sign
in again") may add more.

After sign-in the landing is decided in the screen by `Services/LandingResolver.cs`: Owner opens the
Creator studio and Operator opens Registry & Providers once a provider is connected; until then both
open Hardware & Setup. A Creator keeps the landing the sign-in gave.
