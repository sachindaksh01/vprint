import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './index.css'
import './printji.css'
import App from './App.tsx'
import { applyLook, installKeys, loadLook } from './keys'

applyLook(loadLook())
installKeys()

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
