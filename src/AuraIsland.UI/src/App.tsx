import { Suspense, lazy, useEffect, useState } from 'react';
import { DynamicIsland } from './components/DynamicIsland';
import { SettingsApp } from './components/SettingsApp';

const ShowcaseGallery = lazy(() =>
  import('./components/ShowcaseGallery').then((m) => ({ default: m.ShowcaseGallery }))
);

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
    return (
      <Suspense fallback={null}>
        <ShowcaseGallery hash={hash} />
      </Suspense>
    );
  }

  return <DynamicIsland />;
}
