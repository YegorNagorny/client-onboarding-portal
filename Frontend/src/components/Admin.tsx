import React, { useEffect, useState } from 'react';
import { API_BASE_URL } from '../config';

type Registration = {
    id: string;
    companyName: string;
    vatId: string;
    contactPerson: string;
    email: string;
    phone: string;
    status: string;
    createdAt: string;
    contractPdfPath: string;
    supplyLocations: any[];
    country: string;
    taxNumber: string;
    rejectionReason?: string;
};

export default function Admin() {
    const [registrations, setRegistrations] = useState<Registration[]>([]);
    const [loading, setLoading] = useState(true);
    const [selectedRegistration, setSelectedRegistration] = useState<Registration | null>(null);
    const [rejectReason, setRejectReason] = useState<string>('');
    const [rejectModalOpen, setRejectModalOpen] = useState(false);

    const loadData = () => {
        fetch(`${API_BASE_URL}/api/registrations`)
            .then(res => res.json())
            .then(data => { setRegistrations(data); setLoading(false); })
            .catch(err => { console.error(err); setLoading(false); });
    };

    useEffect(() => { loadData(); }, []);

    const openDetails = async (id: string) => {
        const res = await fetch(`${API_BASE_URL}/api/registrations/${id}`);
        const data = await res.json();
        setSelectedRegistration(data);
        loadData(); // To update the status "UnderReview" visually in the table
    };

    const updateStatus = async (status: string, reason?: string) => {
        if (!selectedRegistration) return;
        await fetch(`${API_BASE_URL}/api/registrations/${selectedRegistration.id}/status`, {
            method: 'PUT',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ status, rejectionReason: reason })
        });
        setSelectedRegistration(null);
        setRejectModalOpen(false);
        loadData();
    };

    if (loading) return <div>Loading data...</div>;

    if (selectedRegistration) {
        return (
            <div className="bg-white shadow rounded-lg p-6 max-w-4xl mx-auto">
                <button onClick={() => setSelectedRegistration(null)} className="text-primary-600 mb-4 font-bold">← Back to Overview</button>
                <div className="flex justify-between items-center mb-6 border-b pb-4">
                    <h1 className="text-2xl font-bold">Detail View: {selectedRegistration.companyName}</h1>
                    <span className={`px-3 py-1 rounded-full text-sm font-bold shadow-sm ${
                        selectedRegistration.status === 'Pending' ? 'bg-yellow-200 text-yellow-700' : 
                        selectedRegistration.status === 'UnderReview' ? 'bg-blue-200 text-blue-700' : 
                        selectedRegistration.status === 'Approved' ? 'bg-green-200 text-green-700' : 
                        'bg-red-200 text-red-700'}`}>
                        {selectedRegistration.status}
                    </span>
                </div>

                <div className="grid grid-cols-2 gap-8">
                    <div>
                        <h2 className="font-bold text-lg mb-2 text-gray-700">Company Details</h2>
                        <div className="bg-gray-50 border p-4 rounded text-sm space-y-1">
                            <p><strong>Registration ID:</strong> <span className="text-gray-500 text-xs font-mono">{selectedRegistration.id}</span></p>
                            <p><strong>Name:</strong> {selectedRegistration.companyName}</p>
                            <p><strong>Contact:</strong> {selectedRegistration.contactPerson} ({selectedRegistration.email})</p>
                            <p><strong>VAT ID / Tax No:</strong> {selectedRegistration.vatId} / {selectedRegistration.taxNumber}</p>
                            <p><strong>Country:</strong> {selectedRegistration.country}</p>
                        </div>
                    </div>
                    
                    <div>
                        <h2 className="font-bold text-lg mb-2 text-gray-700">Supply Locations</h2>
                        <div className="bg-gray-50 border p-4 rounded text-sm space-y-4 max-h-64 overflow-y-auto">
                            {selectedRegistration.supplyLocations.map((loc, i) => (
                                <div key={i} className="border-b pb-2 last:border-b-0">
                                    <p className="font-bold">{loc.locationName || `Location ${i+1}`}</p>
                                    <p>{loc.street} {loc.houseNumber}, {loc.zipCode} {loc.city}</p>
                                    <p className="text-xs text-gray-500">Malo-ID: {loc.maloId}</p>
                                </div>
                            ))}
                        </div>
                    </div>
                </div>

                <div className="mt-8">
                    <h2 className="font-bold text-lg mb-2">Documents</h2>
                    {selectedRegistration.contractPdfPath ? (
                        <a href={`${API_BASE_URL}/api/registrations/${selectedRegistration.id}/download-contract`}
                           target="_blank" rel="noreferrer" className="text-blue-600 underline text-sm">
                           📄 {selectedRegistration.contractPdfPath} 
                        </a>
                    ) : (
                        <p className="text-sm text-gray-500">No documents uploaded.</p>
                    )}
                </div>

                <div className="mt-10 flex gap-4">
                    {selectedRegistration.status !== 'Approved' && selectedRegistration.status !== 'Rejected' && (
                        <>
                            <button onClick={() => updateStatus('Approved')} className="bg-green-600 hover:bg-green-700 shadow text-white px-6 py-2 rounded font-bold">Approve →</button>
                            <button onClick={() => setRejectModalOpen(true)} className="bg-red-600 hover:bg-red-700 shadow text-white px-6 py-2 rounded font-bold">Reject →</button>
                        </>
                    )}
                </div>

                {rejectModalOpen && (
                    <div className="fixed inset-0 bg-black bg-opacity-50 flex items-center justify-center z-50">
                        <div className="bg-white p-6 rounded shadow-lg max-w-lg w-full">
                            <h3 className="text-xl font-bold text-red-600 mb-4">Rejection Reason</h3>
                            <textarea 
                                value={rejectReason}
                                onChange={e => setRejectReason(e.target.value)}
                                placeholder="Please enter reason..." 
                                className="w-full border p-2 rounded mb-4" rows={4} 
                            />
                            <div className="flex justify-end gap-2">
                                <button onClick={() => setRejectModalOpen(false)} className="px-4 py-2 border rounded text-gray-600">Cancel</button>
                                <button onClick={() => updateStatus('Rejected', rejectReason)} disabled={!rejectReason} className="px-4 py-2 bg-red-600 text-white rounded disabled:opacity-50">Confirm</button>
                            </div>
                        </div>
                    </div>
                )}
            </div>
        );
    }

    return (
        <div className="bg-white shadow rounded-lg p-6">
            <h1 className="text-2xl font-bold mb-4">Admin Dashboard</h1>
            <div className="overflow-x-auto">
                <table className="min-w-full bg-white text-sm">
                    <thead>
                        <tr className="bg-gray-100 uppercase text-gray-600 leading-normal text-left border-b-2">
                            <th className="py-3 px-6">Company</th>
                            <th className="py-3 px-6">Contact</th>
                            <th className="py-3 px-6">Date</th>
                            <th className="py-3 px-6">Status</th>
                        </tr>
                    </thead>
                    <tbody className="text-gray-600 font-light">
                        {registrations.map(r => (
                            <tr key={r.id} onClick={() => openDetails(r.id)} className="border-b border-gray-200 hover:bg-gray-100 cursor-pointer transition">
                                <td className="py-3 px-6">
                                    <div className="font-bold">{r.companyName}</div>
                                    <div className="text-xs text-gray-400 font-mono mt-1" onClick={(e) => { e.stopPropagation(); navigator.clipboard.writeText(r.id); alert('ID copied!'); }}>
                                        ID: {r.id} <span className="text-blue-500 hover:text-blue-700 ml-1">(Copy)</span>
                                    </div>
                                </td>
                                <td className="py-3 px-6">
                                    <div>{r.contactPerson}</div>
                                    <div className="text-xs text-gray-400">{r.email}</div>
                                </td>
                                <td className="py-3 px-6 text-sm">
                                    {new Date(r.createdAt).toLocaleDateString()}
                                </td>
                                <td className="py-3 px-6">
                                    <span className={`py-1 px-3 rounded-full text-xs font-bold ${
                                        r.status === 'Pending' ? 'bg-yellow-200 text-yellow-700' : 
                                        r.status === 'UnderReview' ? 'bg-blue-200 text-blue-700' : 
                                        r.status === 'Approved' ? 'bg-green-200 text-green-700' : 
                                        'bg-red-200 text-red-700'}`}>
                                        {r.status}
                                    </span>
                                </td>
                            </tr>
                        ))}
                        {registrations.length === 0 && <tr><td colSpan={4} className="py-6 text-center">No registrations found.</td></tr>}
                    </tbody>
                </table>
            </div>
        </div>
    );
}
