import { createContext, useContext } from 'react'
import type { DashboardLoginRequest, DashboardUser } from '@/features/auth/auth.types'

export type AuthenticationStatus = 'loading' | 'authenticated' | 'anonymous'

interface AuthenticationContextValue {
  status: AuthenticationStatus
  user: DashboardUser | null
  login: (request: DashboardLoginRequest) => Promise<void>
  logout: () => void
}

export const AuthenticationContext = createContext<AuthenticationContextValue | null>(null)

export function useAuthentication() {
  const context = useContext(AuthenticationContext)

  if (!context)
    throw new Error('useAuthentication must be used inside AuthenticationProvider.',)

  return context
}
