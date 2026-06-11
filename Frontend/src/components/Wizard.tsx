import React, { useState } from 'react';
import { useForm, useFieldArray } from 'react-hook-form';
import { API_BASE_URL } from '../config';

export default function Wizard() {
    const [step, setStep] = useState(1);
    const [registrationId, setRegistrationId] = useState<string | null>(null);
    const { register, control, handleSubmit, formState: { errors } } = useForm({
        defaultValues: {
            companyName: '', commercialRegister: '', vatId: '', contactPerson: '', email: '', phone: '', iban: '', country: 'Germany', taxNumber: '', contractualNotes: '',
            supplyLocations: [{ locationName: '', street: '', houseNumber: '', zipCode: '', city: '', maloId: '', consumptionType: 0, annualConsumptionKwh: 0, meterNumber: '', latitude: null, longitude: null, notes: '' }]
        }
    });

    const { fields, append, remove } = useFieldArray({ control, name: 'supplyLocations' });
    const [pdfFile, setPdfFile] = useState<File | null>(null);

    const onSubmitJSON = async (data: any) => {
        data.supplyLocations = data.supplyLocations.map((loc: any) => ({
            ...loc,
            consumptionType: Number(loc.consumptionType),
            annualConsumptionKwh: Number(loc.annualConsumptionKwh),
            latitude: loc.latitude ? Number(loc.latitude) : null,
            longitude: loc.longitude ? Number(loc.longitude) : null,
        }));
        
        const response = await fetch(`${API_BASE_URL}/api/registrations`, {
            method: 'POST', headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(data)
        });
        const result = await response.json();
        setRegistrationId(result.id);
        setStep(3);
    };

    const uploadPdf = async () => {
        if (!pdfFile || !registrationId) return;
        const formData = new FormData();
        formData.append('file', pdfFile);

        await fetch(`${API_BASE_URL}/api/registrations/${registrationId}/upload-contract`, {
            method: 'POST', body: formData
        });
        setStep(4);
    };

    // Helper to prevent non-numeric typing in purely numeric fields without using HTML type="number" (which has arrows)
    const enforceNumeric = (e: React.FormEvent<HTMLInputElement>) => {
        e.currentTarget.value = e.currentTarget.value.replace(/[^0-9]/g, '');
    };

    const formatIdAndIban = (e: React.FormEvent<HTMLInputElement>) => {
        e.currentTarget.value = e.currentTarget.value.toUpperCase().replace(/\s+/g, '');
    };

    return (
        <div className="bg-white shadow rounded-xl p-8 max-w-5xl mx-auto border border-gray-100 mt-10">
            <h2 className="text-3xl font-extrabold text-gray-900 mb-6 border-b pb-4">B2B Customer Registration</h2>
            
            <div className="flex mb-8 space-x-4">
                {[1, 2, 3, 4].map(s => (
                    <div key={s} className={`flex-1 text-center py-2 border-b-4 transition-all duration-300 ${step >= s ? 'border-primary-600 font-bold text-primary-600' : 'border-gray-200 text-gray-400'}`}>
                        Step {s}
                    </div>
                ))}
            </div>

            {step === 1 && (
                <div className="space-y-6 animate-fade-in">
                    <h3 className="text-xl font-semibold mb-4 text-gray-700 border-b pb-2">Company Details</h3>
                    <div className="grid grid-cols-2 gap-6">
                        <div>
                            <input {...register('companyName', { required: "Name is required", pattern: { value: /^[a-zA-Z0-9äöüßÄÖÜ\s\-&.,()]+$/, message: "Invalid characters in name"} })} placeholder="Company Name (Required)*" className="w-full border p-3 rounded shadow-sm focus:ring-primary-500 focus:border-primary-500" />
                            {errors.companyName && <span className="text-red-500 text-xs mt-1 block">{errors.companyName.message as string}</span>}
                        </div>
                        
                        <input {...register('commercialRegister')} placeholder="Commercial Register" className="border p-3 rounded shadow-sm" />
                        
                        <div>
                            {/* VAT ID is typically letters and numbers, e.g. DE123456789. Only alphanumeric characters allowed. */}
                            <input {...register('vatId', { required: "VAT ID is required", pattern: { value: /^[A-Z0-9]+$/, message: "VAT ID must contain letters and digits only (e.g. DE123456789)"} })} onInput={formatIdAndIban} placeholder="VAT ID (Format: DE123456789)*" className="w-full border p-3 rounded shadow-sm" />
                            {errors.vatId && <span className="text-red-500 text-xs mt-1 block">{errors.vatId.message as string}</span>}
                        </div>
                        
                        <div>
                            {/* Tax Number is strictly digits representing German SteuerNr */}
                            <input {...register('taxNumber', { pattern: { value: /^(?:\d{11}|\d{13})$/, message: "Must be exactly 11 or 13 digits"} })} onInput={enforceNumeric} inputMode="numeric" placeholder="Tax Number (11 or 13 digits)" className="w-full border p-3 rounded shadow-sm" />
                            {errors.taxNumber && <span className="text-red-500 text-xs mt-1 block">{errors.taxNumber.message as string}</span>}
                        </div>
                        
                        <select {...register('country')} className="border p-3 rounded shadow-sm">
                            <option value="Germany">Germany</option>
                            <option value="Austria">Austria</option>
                            <option value="Switzerland">Switzerland</option>
                            <option value="United Kingdom">United Kingdom</option>
                            <option value="United States">United States</option>
                            <option value="Other">Other</option>
                        </select>
                        
                        <div>
                            {/* IBAN allows letters and numbers (DE1234...) */}
                            <input {...register('iban', { pattern: { value: /^DE\d{20}$/, message: "German IBAN must start with DE and have exactly 22 characters"} })} onInput={formatIdAndIban} placeholder="IBAN (DE + 20 digits)" className="w-full border p-3 rounded shadow-sm" />
                            {errors.iban && <span className="text-red-500 text-xs mt-1 block">{errors.iban.message as string}</span>}
                        </div>
                        
                        <div>
                            {/* Contact Person only letters and basic characters */}
                            <input {...register('contactPerson', { required: "Contact person is required" })} placeholder="Contact Person*" className="w-full border p-3 rounded shadow-sm" />
                            {errors.contactPerson && <span className="text-red-500 text-xs mt-1 block">{errors.contactPerson.message as string}</span>}
                        </div>
                        
                        <div>
                            <input {...register('email', { required: "Email is required", pattern: { value: /^\S+@\S+$/i, message: "Invalid email address" } })} type="email" placeholder="Email*" className="w-full border p-3 rounded shadow-sm" />
                            {errors.email && <span className="text-red-500 text-xs mt-1 block">{errors.email.message as string}</span>}
                        </div>
                        
                        <div>
                            {/* Phone allows digits, plus, dashes, parentheses and spaces */}
                            <input {...register('phone', { pattern: { value: /^[\d\s+\-\()]*$/, message: "Invalid phone number format" } })} placeholder="Phone (e.g. +49 123 4567)" className="w-full border p-3 rounded shadow-sm col-span-2" />
                            {errors.phone && <span className="text-red-500 text-xs mt-1 block">{errors.phone.message as string}</span>}
                        </div>
                        
                        <textarea {...register('contractualNotes')} placeholder="Additional Contractual Notes (max. 1000 characters)" className="border p-3 rounded shadow-sm col-span-2 h-24" maxLength={1000} />
                    </div>
                    
                    <button onClick={handleSubmit(() => setStep(2))} className="bg-primary-600 text-white px-6 py-3 rounded-lg mt-6 w-full font-bold shadow-lg hover:bg-primary-700 transition">Continue to Supply Locations</button>
                </div>
            )}

            {step === 2 && (
                <div className="space-y-6">
                    <h3 className="text-xl font-semibold mb-4 text-gray-700 border-b pb-2">Supply Locations (max. 10)</h3>
                    {fields.map((item, index) => (
                        <div key={item.id} className="p-6 border border-gray-200 rounded-lg bg-gray-50 flex flex-col gap-4 relative shadow-sm">
                            <h4 className="font-bold text-gray-700 border-b border-gray-200 pb-2">Location {index + 1}</h4>
                            
                            <input {...register(`supplyLocations.${index}.locationName`)} placeholder="Location Name (e.g., Headquarters)" className="border p-2 rounded shadow-sm" />
                            
                            <div className="grid grid-cols-2 gap-4">
                                <div>
                                    <input {...register(`supplyLocations.${index}.street`, { required: "Street is required" })} placeholder="Street*" className="w-full border p-2 rounded shadow-sm" />
                                    {errors?.supplyLocations?.[index]?.street && <span className="text-red-500 text-xs mt-1 block">{errors.supplyLocations[index]?.street?.message as string}</span>}
                                </div>
                                
                                <div>
                                    <input {...register(`supplyLocations.${index}.houseNumber`, { required: "House number is required" })} placeholder="House No. (e.g. 12A)*" className="w-full border p-2 rounded shadow-sm" />
                                    {errors?.supplyLocations?.[index]?.houseNumber && <span className="text-red-500 text-xs mt-1 block">{errors.supplyLocations[index]?.houseNumber?.message as string}</span>}
                                </div>
                                
                                <div>
                                    {/* Strictly 5 digits allowed */}
                                    <input {...register(`supplyLocations.${index}.zipCode`, { required: "Zip Code required", pattern: { value: /^\d{5}$/, message: "Must be exactly 5 digits" } })} onInput={enforceNumeric} inputMode="numeric" maxLength={5} placeholder="Zip Code (5 digits)*" className="w-full border p-2 rounded shadow-sm" />
                                    {errors?.supplyLocations?.[index]?.zipCode && <span className="text-red-500 text-xs mt-1 block">{errors.supplyLocations[index]?.zipCode?.message as string}</span>}
                                </div>
                                
                                <div>
                                    <input {...register(`supplyLocations.${index}.city`, { required: "City required" })} placeholder="City*" className="w-full border p-2 rounded shadow-sm" />
                                    {errors?.supplyLocations?.[index]?.city && <span className="text-red-500 text-xs mt-1 block">{errors.supplyLocations[index]?.city?.message as string}</span>}
                                </div>
                                
                                <input {...register(`supplyLocations.${index}.latitude`)} type="number" step="any" placeholder="Latitude (optional)" className="border p-2 rounded shadow-sm" />
                                <input {...register(`supplyLocations.${index}.longitude`)} type="number" step="any" placeholder="Longitude (optional)" className="border p-2 rounded shadow-sm" />
                                
                                <div>
                                    {/* Malo-ID strictly 11 digits */}
                                    <input {...register(`supplyLocations.${index}.maloId`, { pattern: { value: /^\d{11}$/, message: "Must be exactly 11 digits" } })} onInput={enforceNumeric} inputMode="numeric" maxLength={11} placeholder="MaLo-ID (11 digits)" className="w-full border p-2 rounded shadow-sm" />
                                    {errors?.supplyLocations?.[index]?.maloId && <span className="text-red-500 text-xs mt-1 block">{errors.supplyLocations[index]?.maloId?.message as string}</span>}
                                </div>
                                
                                <input {...register(`supplyLocations.${index}.meterNumber`)} placeholder="Meter Number" className="border p-2 rounded shadow-sm" />
                            </div>
                            
                            <select {...register(`supplyLocations.${index}.consumptionType`)} className="border p-2 rounded shadow-sm">
                                <option value="0">Office / Administration</option>
                                <option value="1">Production / Industry</option>
                                <option value="2">Warehouse / Logistics</option>
                                <option value="3">Retail / Branch</option>
                                <option value="4">Other</option>
                            </select>
                            
                            <div>
                                <input type="number" min="0" {...register(`supplyLocations.${index}.annualConsumptionKwh`)} placeholder="Annual Consumption (kWh)" className="w-full border p-2 rounded shadow-sm" />
                            </div>
                            
                            <textarea {...register(`supplyLocations.${index}.notes`)} placeholder="Delivery Notes..." className="border p-2 rounded shadow-sm h-16" maxLength={500} />

                            {fields.length > 1 && (
                                <button type="button" onClick={() => remove(index)} className="absolute top-4 right-6 text-white bg-red-500 hover:bg-red-600 text-xs px-3 py-1 rounded shadow">Remove</button>
                            )}
                        </div>
                    ))}
                    
                    {fields.length < 10 && (
                        <button type="button" onClick={() => append({ locationName: '', street: '', houseNumber: '', zipCode: '', city: '', maloId: '', consumptionType: 0, annualConsumptionKwh: 0, meterNumber: '', latitude: null, longitude: null, notes: '' })} 
                            className="bg-primary-50 text-primary-700 font-bold w-full text-center p-3 border-2 border-dashed border-primary-300 rounded-lg shadow-sm hover:bg-primary-100 transition">
                            + Add another Supply Location
                        </button>
                    )}
                    
                    <div className="flex justify-between mt-8">
                        <button onClick={() => setStep(1)} className="text-gray-600 bg-gray-100 hover:bg-gray-200 px-6 py-3 rounded-lg font-bold transition">Back</button>
                        <button onClick={handleSubmit(onSubmitJSON)} className="bg-primary-600 text-white px-8 py-3 rounded-lg font-bold shadow-lg hover:bg-primary-700 transition">
                            Submit Data
                        </button>
                    </div>
                </div>
            )}

            {step === 3 && (
                <div className="space-y-6 text-center py-12 animate-fade-in">
                    <div className="w-16 h-16 mx-auto bg-green-100 rounded-full flex items-center justify-center">
                        <span className="text-2xl">✓</span>
                    </div>
                    <h3 className="text-2xl font-bold mb-2 text-gray-800">Data Saved!</h3>
                    <p className="text-gray-600 max-w-md mx-auto mb-8">
                        Please upload the signed energy supply contract as a PDF (Max. 10MB) to complete the process.
                    </p>
                    <div className="flex flex-col items-center gap-4 bg-gray-50 border border-gray-200 p-8 rounded-xl max-w-sm mx-auto shadow-sm">
                        <input type="file" accept="application/pdf" onChange={(e) => setPdfFile(e.target.files?.[0] || null)} className="w-full text-sm text-gray-500 file:mr-4 file:py-2 file:px-4 file:rounded-full file:border-0 file:text-sm file:font-semibold file:bg-primary-50 file:text-primary-700 hover:file:bg-primary-100" />
                        <button onClick={uploadPdf} disabled={!pdfFile} className="w-full bg-primary-600 text-white px-6 py-3 rounded-lg font-bold shadow-md hover:bg-primary-700 disabled:opacity-50 disabled:cursor-not-allowed transition">
                            Upload & Complete
                        </button>
                    </div>
                </div>
            )}

            {step === 4 && (
                <div className="text-center py-16 animate-fade-in">
                    <div className="text-6xl mb-6">🎉</div>
                    <h3 className="text-4xl font-extrabold text-green-600 mb-4">Successfully Submitted!</h3>
                    <p className="text-gray-600 text-lg mb-8 max-w-md mx-auto">
                        Your registration has been submitted to OK Energy and is now in 'Pending' status. We will review your data shortly.
                    </p>
                    <button onClick={() => window.location.reload()} className="text-primary-600 font-bold hover:underline">Start New Registration</button>
                </div>
            )}
        </div>
    );
}
