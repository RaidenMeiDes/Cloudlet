import { useEffect, useState } from 'react';
import { DynamicIsland } from './components/DynamicIsland';
import { SettingsApp } from './components/SettingsApp';

export default function App() {
  const [hash, setHash] = useState(() => window.location.hash || '#/');

  useEffect(() => {
    const onHash = () => setHash(window.location.hash || '#/');
    window.addEventListener('hashchange', onHash);
    return () => window.removeEventListener('hashchange', onHash);
  }, []);

  if (hash.startsWith('#/settings')) {
    return <SettingsApp />;
  }

  return <DynamicIsland />;
}
