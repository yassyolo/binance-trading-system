import { useState } from 'react'
import { Search } from 'lucide-react'

import { PageHeader } from '@/components/layout/PageHeader'
import { Button } from '@/components/ui/Button'
import { PageSection } from '@/components/ui/PageSection'
import { BotSelect } from '@/features/bots/BotSelect'
import { optimizationBots } from '@/features/bots/bot-options'
import { CreateOptimizationForm } from '@/features/optimization/CreateOptimizationForm'
import { OptimizationJobPanel } from '@/features/optimization/OptimizationJobPanel'
import { OptimizationRuns } from '@/features/optimization/OptimizationRuns'
import { OptimizationTrials } from '@/features/optimization/OptimizationTrials'
import { WalkForwardWindows } from '@/features/optimization/WalkForwardWindows'
import type { JobAcceptedDto } from '@/types/optimization'

export function OptimizationPage() {
  const [acceptedJob, setAcceptedJob] = useState<JobAcceptedDto | null>(null)

  const [botDraft, setBotDraft] = useState('')
  const [botName, setBotName] = useState<string | undefined>()

  const [optimizationSkip, setOptimizationSkip] = useState(0)
  const [walkForwardSkip, setWalkForwardSkip] = useState(0)

  const [selectedOptimizationRunId, setSelectedOptimizationRunId] =
    useState<string | null>(null)

  const [selectedWalkForwardRunId, setSelectedWalkForwardRunId] =
    useState<string | null>(null)

  const take = 50

  function applyBotFilter() {
    setBotName(botDraft.trim() || undefined)

    setOptimizationSkip(0)
    setWalkForwardSkip(0)

    setSelectedOptimizationRunId(null)
    setSelectedWalkForwardRunId(null)
  }

  const filter = (
    <div className="flex gap-2">
      <BotSelect
        className="h-8 w-44 rounded-xl border border-[var(--color-border)] bg-[var(--color-app)] px-3 text-xs outline-none focus:border-[#454954]"
        value={botDraft}
        includeAll
        allowedBots={optimizationBots}
        onChange={setBotDraft}
      />

      <Button
        size="sm"
        leftIcon={<Search size={14} />}
        onClick={applyBotFilter}
      >
        Filter
      </Button>
    </div>
  )

  return (
    <>
      <PageHeader
        title="Optimization"
        description="Parameter optimization and walk-forward validation with separate persisted results and details."
      />

      <main className="space-y-10 p-8">
        <PageSection title="Create optimization / walk-forward">
          <CreateOptimizationForm onAccepted={setAcceptedJob} />
        </PageSection>

        {acceptedJob && (<OptimizationJobPanel job={acceptedJob} />)}

        <PageSection title="Optimization runs" actions={filter}>
          <OptimizationRuns
            runType="Optimization"
            botName={botName}
            skip={optimizationSkip}
            take={take}
            selectedRunId={selectedOptimizationRunId}
            onSelect={setSelectedOptimizationRunId}
            onPrevious={() =>
              setOptimizationSkip((current) =>
                Math.max(0, current - take),
              )
            }
            onNext={() =>
              setOptimizationSkip((current) => current + take)
            }
          />
        </PageSection>

        <PageSection
          title="Optimization details"
          description={
            selectedOptimizationRunId
              ? `Ranked parameter trials for ${selectedOptimizationRunId}`
              : 'Select an optimization run above.'
          }
        >
          <OptimizationTrials
            runId={selectedOptimizationRunId}
          />
        </PageSection>

        <PageSection title="Walk-forward runs" actions={filter}>
          <OptimizationRuns
            runType="WalkForward"
            botName={botName}
            skip={walkForwardSkip}
            take={take}
            selectedRunId={selectedWalkForwardRunId}
            onSelect={setSelectedWalkForwardRunId}
            onPrevious={() =>
              setWalkForwardSkip((current) =>
                Math.max(0, current - take),
              )
            }
            onNext={() =>
              setWalkForwardSkip((current) => current + take)
            }
          />
        </PageSection>

        <PageSection
          title="Walk-forward details"
          description={
            selectedWalkForwardRunId
              ? `Persisted train/test windows for ${selectedWalkForwardRunId}`
              : 'Select a walk-forward run above.'
          }
        >
          <WalkForwardWindows
            runId={selectedWalkForwardRunId}
          />
        </PageSection>
      </main>
    </>
  )
}