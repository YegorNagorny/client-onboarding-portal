import React, { useState, useEffect } from 'react';
import Wizard from './components/Wizard';
import Admin from './components/Admin';

function App() {
  const [currentPath, setCurrentPath] = useState(window.location.pathname);

  useEffect(() => {
    const onLocationChange = () => {
      setCurrentPath(window.location.pathname);
    };

    window.addEventListener('popstate', onLocationChange);
    return () => window.removeEventListener('popstate', onLocationChange);
  }, []);

  return (
    <div className="min-h-screen">
      <nav className="bg-white shadow">
        <div className="max-w-7xl mx-auto px-4 sm:px-6 lg:px-8">
          <div className="flex justify-between h-16">
            <div className="flex">
              <div className="flex-shrink-0 flex items-center cursor-pointer" onClick={() => { window.history.pushState({}, '', '/'); setCurrentPath('/'); }}>
                <span className="text-2xl font-bold text-primary-600">⚡ OK Energy</span>
              </div>
            </div>
            <div className="flex items-center">
              <button 
                onClick={() => { window.history.pushState({}, '', '/admin'); setCurrentPath('/admin'); }}
                className="text-sm text-gray-500 hover:text-gray-900 mx-4">
                Admin Portal
              </button>
            </div>
          </div>
        </div>
      </nav>

      <main className="max-w-7xl mx-auto py-6 sm:px-6 lg:px-8">
        {currentPath === '/admin' ? <Admin /> : <Wizard />}
      </main>
    </div>
  );
}

export default App;
