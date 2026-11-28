import {
  createBrowserRouter,
  Navigate,
} from 'react-router'

import { AppShell } from '@/components/layout/AppShell'
import { RequireAuthentication } from '@/features/auth/RequireAuthentication'
import { NotFoundPage } from '@/app/NotFoundPage'

const loadingPage = <main className="p-8" role="status">Loading?</main>

export const router =
  createBrowserRouter([
    {
      path: '/login',
      hydrateFallbackElement: loadingPage,
      lazy: async () => ({ Component: (await import('@/features/auth/LoginPage')).LoginPage }),
    },
    {
      hydrateFallbackElement: loadingPage,
      element: <RequireAuthentication />,
      children: [
        {
          path: '/',
          element: ( <Navigate to="/overview" replace />),
        },
        {
          element: <AppShell />,
          children: [
            {
              path: '/overview',
              lazy: async () => ({ Component: (await import('@/features/overview/OverviewPage')).OverviewPage }),
            },
            {
              path: '/bots',
              lazy: async () => ({ Component: (await import('@/features/bots/BotsPage')).BotsPage }),
            },
            {
              path: '/bots/:botName',
              lazy: async () => ({ Component: (await import('@/features/bots/BotDetailsPage')).BotDetailsPage }),
            },
            {
              path: '/signals',
              lazy: async () => ({ Component: (await import('@/features/history/SignalsPage')).SignalsPage }),
            },
            {
              path: '/positions',
              lazy: async () => ({ Component: (await import('@/features/history/PositionsPage')).PositionsPage }),
            },
            {
              path: '/trades',
              lazy: async () => ({ Component: (await import('@/features/history/TradesPage')).TradesPage }),
            },
            {
              path: '/analytics',
              lazy: async () => ({ Component: (await import('@/features/analytics/AnalyticsPage')).AnalyticsPage }),
            },
            {
              path: '/backtests',
              lazy: async () => ({ Component: (await import('@/features/backtests/BacktestsPage')).BacktestsPage }),
            },
            {
              path: '/health',
              lazy: async () => ({ Component: (await import('@/features/operations/HealthPage')).HealthPage }),
            },
            {
              path: '/alerts',
              lazy: async () => ({ Component: (await import('@/features/operations/AlertsPage')).AlertsPage }),
            },
            {
              path: '/audit',
              lazy: async () => ({ Component: (await import('@/features/operations/AuditPage')).AuditPage }),
            },
            {
              path: '*',
              element: <NotFoundPage />,
            },
          ],
        },
      ],
    },
  ])
