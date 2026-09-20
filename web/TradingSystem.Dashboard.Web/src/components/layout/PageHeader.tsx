interface PageHeaderProps {
  title: string
  description?: string
}

export function PageHeader({ title, description }: PageHeaderProps) {
  return (
    <header className="flex min-h-[88px] items-center justify-between border-b border-[var(--color-border)] px-8">
      <div>
        <h1 className="text-xl font-semibold tracking-tight">{title}</h1>
        {description && ( <p className="mt-1 text-sm text-[var(--color-text-secondary)]">{description}</p>)}
      </div>
    </header>
  )
}
