// Temporary static list. Later the Rust registry (unikit-core) supplies this through a Tauri command.
export interface Category {
  id: string
  name: string
  ready: boolean
}

export const categories: Category[] = [
  { id: 'pdf', name: 'PDF', ready: true },
  { id: 'image', name: 'Image', ready: false },
  { id: 'text', name: 'Text & Data', ready: false },
  { id: 'media', name: 'Audio & Video', ready: false },
  { id: 'files', name: 'Files & Archives', ready: false },
]
