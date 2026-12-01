import { useEffect, useState } from 'react';
import { DynamicIsland } from './components/DynamicIsland';
import { SettingsApp } from './components/SettingsApp';
import { ShowcaseGallery } from './components/ShowcaseGallery';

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

  if (hash.startsWith('#/showcase')) {
    return <ShowcaseGallery hash={hash} />;
  }

  return <DynamicIsland />;
}
