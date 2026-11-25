'use client';

/**
 * Proveedor de autenticación (roadmap §18): sesión con Firebase
 * Authentication en el cliente + perfil/permisos reales desde la API.
 *
 * - El ID Token se registra en el api-client y se refresca automáticamente
 *   por el SDK de Firebase en cada request.
 * - Los permisos efectivos vienen del backend (`/auth/permissions`) y solo
 *   se usan para ocultar UI: la seguridad real es del backend (BR-003).
 */

import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import {
  GoogleAuthProvider,
  getRedirectResult,
  onAuthStateChanged,
  sendPasswordResetEmail,
  signInWithEmailAndPassword,
  signInWithPopup,
  signInWithRedirect,
  signOut,
  type User,
} from 'firebase/auth';
import { getFirebaseAuth, isFirebaseConfigured } from '@/config/firebase';
import { setAuthTokenGetter, ApiError } from '@/services/api-client';
import {
  getMe,
  getMyPermissions,
  getMyProfile,
  provisionGoogleAccount,
} from '@/services/auth';
import type { AuthProfile, AuthUser } from '@/types/api';

interface AuthContextValue {
  /** false cuando faltan las variables NEXT_PUBLIC_FIREBASE_*. */
  configured: boolean;
  /** true mientras se resuelve el estado inicial de sesión. */
  initializing: boolean;
  /** Usuario de Firebase (null sin sesión). */
  firebaseUser: User | null;
  /** Identidad de la API (/auth/me). */
  profile: AuthUser | null;
  /** Perfil del usuario interno (/auth/profile). */
  account: AuthProfile | null;
  /** Permisos efectivos del backend. */
  permissions: string[];
  profileLoading: boolean;
  /** Aviso cuando el uid no tiene usuario interno habilitado. */
  accessDenied: boolean;
  error: string | null;
  can: (permission: string) => boolean;
  login: (email: string, password: string) => Promise<void>;
  /** Inicia sesión con Google (popup, con fallback a redirección). */
  loginWithGoogle: () => Promise<void>;
  logout: () => Promise<void>;
  /** Envía el correo de recuperación de contraseña de Firebase. */
  sendPasswordReset: (email: string) => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

/**
 * Reintenta una operación ante fallos transitorios (red o 5xx). Los
 * errores 4xx son definitivos y se propagan de inmediato.
 */
async function withTransientRetry<T>(operation: () => Promise<T>, attempts = 3): Promise<T> {
  let lastError: unknown;
  for (let attempt = 1; attempt <= attempts; attempt += 1) {
    try {
      return await operation();
    } catch (err) {
      lastError = err;
      const retriable =
        !(err instanceof ApiError) || err.status >= 500 || err.status === 0;
      if (!retriable || attempt === attempts) {
        throw err;
      }
      await new Promise((resolve) => setTimeout(resolve, 400 * attempt));
    }
  }
  throw lastError;
}

/** Código público de un error del SDK de Firebase ('' si no lo tiene). */
function firebaseErrorCode(err: unknown): string {
  return err && typeof err === 'object' && 'code' in err
    ? String((err as { code: unknown }).code)
    : '';
}

/**
 * Registra en consola el código `auth/...` para poder diagnosticar el fallo
 * sin exponer datos sensibles (el código es público y no contiene tokens).
 */
function logFirebaseError(context: string, err: unknown): string {
  const code = firebaseErrorCode(err);
  const message = err instanceof Error ? err.message : String(err);
  console.warn(`[auth] ${context} falló`, { code: code || '(sin código)', message });
  return code;
}

/**
 * Códigos en los que conviene reintentar con redirección en lugar de popup:
 * el navegador no puede abrir la ventana emergente (bloqueo o entorno que no
 * la soporta). No se reintenta si el usuario cerró o canceló el popup.
 */
const POPUP_FALLBACK_CODES = new Set([
  'auth/popup-blocked',
  'auth/operation-not-supported-in-this-environment',
  'auth/web-storage-unsupported',
]);

/** Mensajes de error de Firebase en español (códigos públicos del SDK). */
function mapFirebaseError(code: string, fallback?: string): string {
  switch (code) {
    case 'auth/invalid-credential':
    case 'auth/wrong-password':
    case 'auth/user-not-found':
      return 'Email o contraseña incorrectos.';
    case 'auth/too-many-requests':
      return 'Demasiados intentos. Esperá unos minutos y volvé a intentar.';
    case 'auth/invalid-email':
      return 'El email no tiene un formato válido.';
    case 'auth/network-request-failed':
      return 'Sin conexión con el servidor de autenticación.';
    case 'auth/timeout':
      return 'La operación tardó demasiado. Revisá tu conexión e intentá de nuevo.';
    case 'auth/popup-closed-by-user':
    case 'auth/cancelled-popup-request':
      return 'Cancelaste el ingreso con Google.';
    case 'auth/popup-blocked':
      return 'El navegador bloqueó la ventana de Google. Habilitá las ventanas emergentes e intentá de nuevo.';
    case 'auth/account-exists-with-different-credential':
      return 'Ya existe una cuenta con ese email usando otro método de ingreso.';
    case 'auth/credential-already-in-use':
      return 'Esa cuenta de Google ya está vinculada a otro usuario.';
    case 'auth/operation-not-allowed':
      return 'El ingreso con Google no está habilitado en Firebase.';
    case 'auth/unauthorized-domain':
      return 'Este dominio no está autorizado en Firebase Authentication. Agregalo en Firebase Console → Authentication → Settings → Authorized domains.';
    case 'auth/app-not-authorized':
      return 'Este sitio no está autorizado para usar Firebase Authentication. Revisá la configuración de la API key y los dominios autorizados.';
    case 'auth/invalid-api-key':
      return 'La configuración de Firebase del sitio no es válida. Revisá las variables NEXT_PUBLIC_FIREBASE_*.';
    case 'auth/internal-error':
      return 'Firebase rechazó la operación por un error interno. Revisá la configuración del proyecto y la consola del navegador.';
    case 'auth/web-storage-unsupported':
      return 'El navegador bloquea el almacenamiento necesario para la sesión. Habilitá cookies y almacenamiento del sitio (o salí del modo privado).';
    case 'auth/operation-not-supported-in-this-environment':
      return 'Este navegador no permite el ingreso con ventana emergente. Se intentará con redirección.';
    case 'auth/user-disabled':
      return 'La cuenta está deshabilitada. Contactá al administrador del sistema.';
    default:
      return fallback ?? 'No se pudo iniciar sesión. Revisá la configuración e intentá de nuevo.';
  }
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [initializing, setInitializing] = useState(isFirebaseConfigured);
  const [firebaseUser, setFirebaseUser] = useState<User | null>(null);
  const [profile, setProfile] = useState<AuthUser | null>(null);
  const [account, setAccount] = useState<AuthProfile | null>(null);
  const [permissions, setPermissions] = useState<string[]>([]);
  const [profileLoading, setProfileLoading] = useState(false);
  const [accessDenied, setAccessDenied] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const userRef = useRef<User | null>(null);
  const provisionedUidsRef = useRef<Set<string>>(new Set());
  // Error del flujo popup→redirect que debe sobrevivir al primer
  // onAuthStateChanged(null) hasta que la UI pueda mostrarlo.
  const redirectErrorRef = useRef<string | null>(null);
  useEffect(() => {
    userRef.current = firebaseUser;
  }, [firebaseUser]);

  // El api-client pide el token vigente en cada request (se refresca solo).
  useEffect(() => {
    setAuthTokenGetter(async () => {
      const user = userRef.current;
      if (!user) {
        return null;
      }
      try {
        return await user.getIdToken();
      } catch {
        return null;
      }
    });
  }, []);

  const loadProfile = useCallback(async () => {
    setProfileLoading(true);
    setAccessDenied(false);
    setError(null);
    try {
      // Los tres requests comparten el mismo token vigente. Los reintentos
      // sólo cubren fallos transitorios (red/5xx); los 4xx son definitivos.
      const [me, perms, accountData] = await Promise.all([
        withTransientRetry(() => getMe()),
        withTransientRetry(() => getMyPermissions()),
        withTransientRetry(() => getMyProfile()),
      ]);
      setProfile(me);
      setPermissions(perms.codigos ?? []);
      setAccount(accountData);
    } catch (err) {
      setProfile(null);
      setPermissions([]);
      setAccount(null);
      if (err instanceof ApiError && err.status === 404) {
        // Token válido pero sin usuario interno habilitado.
        setAccessDenied(true);
      } else if (err instanceof ApiError && err.status === 401) {
        setError('La sesión no es válida. Cerrá sesión e ingresá de nuevo.');
      } else {
        setError('No se pudo cargar el perfil desde la API.');
      }
    } finally {
      setProfileLoading(false);
    }
  }, []);

  useEffect(() => {
    if (!isFirebaseConfigured) {
      // `initializing` ya arranca en false sin configuración.
      return;
    }

    const auth = getFirebaseAuth();
    if (!auth) {
      return;
    }

    // Completa el flujo popup→redirect: cuando el navegador no puede abrir
    // ventanas emergentes, signInWithRedirect navega fuera y al volver el SDK
    // resuelve la sesión acá. Si el flujo falló, se informa en la UI.
    void getRedirectResult(auth).catch((err) => {
      const message = mapFirebaseError(
        logFirebaseError('getRedirectResult', err),
        'No se pudo completar el ingreso con Google. Intentá de nuevo.'
      );
      redirectErrorRef.current = message;
      setError(message);
    });

    const unsubscribe = onAuthStateChanged(auth, async (user) => {
      // El ref debe actualizarse en el callback y no (solo) en el efecto:
      // loadProfile() arranca en este mismo tick y el getter del token lee
      // userRef.current. Si esperara al re-render, el primer request saldría
      // sin Authorization y la API respondería 401.
      userRef.current = user;
      setFirebaseUser(user);
      setInitializing(false);
      if (user) {
        // Hay sesión: cualquier error de un redirect previo ya no aplica.
        redirectErrorRef.current = null;
        // Las cuentas de Google no pasan por el autorregistro con contraseña:
        // se aprovisionan en el backend (idempotente) antes de cargar el
        // perfil para que el primer /auth/profile no responda 404.
        const esGoogle = user.providerData.some((p) => p.providerId === 'google.com');
        let provisionError: string | null = null;
        if (esGoogle && !provisionedUidsRef.current.has(user.uid)) {
          try {
            // Reintenta sólo fallos transitorios (red/5xx): un 4xx es
            // definitivo y debe mostrar su motivo real.
            await withTransientRetry(() => provisionGoogleAccount());
            provisionedUidsRef.current.add(user.uid);
            redirectErrorRef.current = null;
          } catch (err) {
            logFirebaseError('provisionGoogleAccount', err);
            provisionError =
              err instanceof ApiError
                ? err.message
                : 'No se pudo habilitar tu cuenta en el sistema.';
          }
        }
        await loadProfile();
        if (provisionError) {
          // Después de loadProfile para no pisar el mensaje (él limpia error).
          setError(provisionError);
        }
      } else {
        setProfile(null);
        setPermissions([]);
        setAccount(null);
        setAccessDenied(false);
        // Conserva el error del redirect (si lo hubo) para que la pantalla
        // de ingreso pueda explicar por qué no se completó la sesión.
        setError(redirectErrorRef.current);
      }
    });

    return unsubscribe;
  }, [loadProfile]);

  const login = useCallback(async (email: string, password: string) => {
    const auth = getFirebaseAuth();
    if (!auth) {
      throw new Error('Firebase no está configurado.');
    }
    try {
      await signInWithEmailAndPassword(auth, email, password);
    } catch (err) {
      throw new Error(mapFirebaseError(logFirebaseError('signInWithEmailAndPassword', err)));
    }
  }, []);

  const loginWithGoogle = useCallback(async () => {
    const auth = getFirebaseAuth();
    if (!auth) {
      throw new Error('Firebase no está configurado.');
    }
    // Un nuevo intento descarta el error de un redirect anterior.
    redirectErrorRef.current = null;
    const provider = new GoogleAuthProvider();
    provider.setCustomParameters({ prompt: 'select_account' });
    try {
      // El aprovisionamiento del usuario interno y la carga del perfil los
      // dispara onAuthStateChanged al completarse el popup.
      await signInWithPopup(auth, provider);
    } catch (err) {
      const code = logFirebaseError('signInWithPopup', err);
      if (POPUP_FALLBACK_CODES.has(code)) {
        // Navegadores que bloquean la ventana emergente: reintentar con
        // redirección en la misma pestaña. Al volver, getRedirectResult
        // completa la sesión y onAuthStateChanged hace el aprovisionamiento.
        try {
          await signInWithRedirect(auth, provider);
          return;
        } catch (redirectErr) {
          const redirectCode = logFirebaseError('signInWithRedirect', redirectErr);
          throw new Error(mapFirebaseError(redirectCode));
        }
      }
      throw new Error(mapFirebaseError(code));
    }
  }, []);

  const logout = useCallback(async () => {
    const auth = getFirebaseAuth();
    if (auth) {
      await signOut(auth);
    }
    setProfile(null);
    setPermissions([]);
    setAccount(null);
    setAccessDenied(false);
  }, []);

  const sendPasswordReset = useCallback(async (email: string) => {
    const auth = getFirebaseAuth();
    if (!auth) {
      throw new Error('Firebase no está configurado.');
    }
    try {
      await sendPasswordResetEmail(auth, email);
    } catch (err) {
      const code = logFirebaseError('sendPasswordResetEmail', err);
      if (code === 'auth/user-not-found') {
        throw new Error('No existe una cuenta con ese email.');
      }
      throw new Error(
        mapFirebaseError(code, 'No se pudo enviar el correo de recuperación. Intentá de nuevo.')
      );
    }
  }, []);

  const can = useCallback(
    (permission: string) => permissions.includes(permission),
    [permissions]
  );

  const value = useMemo<AuthContextValue>(
    () => ({
      configured: isFirebaseConfigured,
      initializing,
      firebaseUser,
      profile,
      account,
      permissions,
      profileLoading,
      accessDenied,
      error,
      can,
      login,
      loginWithGoogle,
      logout,
      sendPasswordReset,
    }),
    [
      initializing,
      firebaseUser,
      profile,
      account,
      permissions,
      profileLoading,
      accessDenied,
      error,
      can,
      login,
      loginWithGoogle,
      logout,
      sendPasswordReset,
    ]
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

/** Acceso al contexto de autenticación. Debe usarse dentro de AuthProvider. */
export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error('useAuth debe usarse dentro de <AuthProvider>.');
  }
  return context;
}
