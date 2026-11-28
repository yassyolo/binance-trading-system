import { useCallback, useEffect, useMemo, useState, type ReactNode,} from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { authenticationExpiredEvent, clearAccessToken, getAccessToken, setAccessToken } from '@/api/auth-token'
import { getCurrentDashboardUser, loginDashboard } from '@/features/auth/auth.api'
import type { DashboardLoginRequest,DashboardUser } from '@/features/auth/auth.types'

import { AuthenticationContext, type AuthenticationStatus } from '@/features/auth/auth-context'

export function AuthenticationProvider({
  children,
}: {
  children: ReactNode
}) {
  const queryClient = useQueryClient()
  const [status, setStatus] = useState<AuthenticationStatus>(() => getAccessToken() ? 'loading' : 'anonymous')
  const [user, setUser] = useState<DashboardUser | null>(null)
 
  const becomeAnonymous = useCallback(() => {
      clearAccessToken()
      setUser(null)
      setStatus('anonymous')
      queryClient.clear()
    }, [queryClient])

  useEffect(() => {
    function onExpired() {
      becomeAnonymous()
    }

    window.addEventListener(authenticationExpiredEvent, onExpired)

    return () => window.removeEventListener(authenticationExpiredEvent, onExpired)
  }, [becomeAnonymous])

  useEffect(() => {
    const token = getAccessToken()
    if (!token)
      return

    const controller = new AbortController()

    void getCurrentDashboardUser(controller.signal)
      .then((currentUser) => {
        if (controller.signal.aborted || getAccessToken() !== token)
          return

        setUser(currentUser)
        setStatus('authenticated')
      })
      .catch(() => {
        if (!controller.signal.aborted && getAccessToken() === token)
          becomeAnonymous()
      })

    return () => controller.abort()
  }, [becomeAnonymous])

  const login =
    useCallback(
      async (request: DashboardLoginRequest,) => {
        const response = await loginDashboard(request)

        setAccessToken(response.accessToken)
        setUser({userName: response.userName, displayName: response.displayName, roles: response.roles,})
        setStatus('authenticated')
        queryClient.clear()
      },
      [queryClient],
    )

  const value = useMemo(() => ({status, user, login, logout: becomeAnonymous}),
    [status, user, login, becomeAnonymous])

  return <AuthenticationContext.Provider value={value}> {children} </AuthenticationContext.Provider>
}
