import { useState } from 'react'
import { categories } from './categories'
import NUpTool from './tools/NUpTool'

export default function App() {
  const [active, setActive] = useState('pdf')
  const current = categories.find((c) => c.id === active)

  return (
    <div className="flex h-screen bg-white text-slate-900 dark:bg-slate-900 dark:text-slate-100">
      <aside className="w-56 shrink-0 border-r border-slate-200 p-3 dark:border-slate-700">
        <h1 className="mb-4 px-2 text-lg font-semibold">UniKit</h1>
        <nav className="flex flex-col gap-1">
          {categories.map((c) => (
            <button
              key={c.id}
              onClick={() => setActive(c.id)}
              className={`rounded px-2 py-1.5 text-left text-sm ${
                active === c.id
                  ? 'bg-blue-600 text-white'
                  : 'hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              {c.name}
              {!c.ready && <span className="ml-2 text-xs opacity-60">soon</span>}
            </button>
          ))}
        </nav>
      </aside>
      <main className="flex-1 overflow-auto p-6">
        <h2 className="mb-4 text-xl font-semibold">{current?.name}</h2>
        {active === 'pdf' ? (
          <NUpTool />
        ) : (
          <p className="text-sm text-slate-500">
            {current?.ready
              ? 'No tools added yet. Tools will appear here as they are built.'
              : 'This category is planned.'}
          </p>
        )}
      </main>
    </div>
  )
}
