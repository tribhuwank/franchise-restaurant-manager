import { NativeModule, requireOptionalNativeModule } from 'expo';
import { useEffect, useRef, useState } from 'react';
import { shop, type PhoneCode } from './api';
import { codeIn } from './code-in';

declare class SmsCode extends NativeModule<{ onText: (e: { text: string }) => void }> { listen(): void; stop(): void }

/** Our own Android module in modules/sms-code. Null on iPhone and in a browser, where the keyboard may suggest the code instead. */
const sms = requireOptionalNativeModule<SmsCode>('SmsCode');

/** Waits for our text and hands over its code, without permission to read texts. Returns a way to stop. */
function listenForCode(onCode: (code: string) => void): () => void {
  if (!sms) return () => {};
  const waiting = sms.addListener('onText', ({ text }) => { const code = codeIn(text); if (code) onCode(code); });
  sms.listen();
  return () => { waiting.remove(); sms.stop(); };
}

/** One texted code: asking for it, filling it in when it arrives, and forgetting it. */
export function useTextedCode() {
  const [sent, setSent] = useState<PhoneCode | null>(null);
  const [code, setCode] = useState('');
  const stop = useRef<(() => void) | null>(null);
  const stopListening = () => { stop.current?.(); stop.current = null; };
  useEffect(() => stopListening, []);
  return {
    sent, code, setCode, stopListening,
    /** False when no text can be sent. onArrived runs when the phone reads the code from the text. */
    async ask(countryCode: string, phone: string, onArrived: (code: string) => void) {
      stopListening();
      setCode('');
      // Listening starts first, because the text can arrive before the server's answer.
      stop.current = listenForCode(c => { setCode(c); onArrived(c); });
      try {
        const c = await shop<PhoneCode>('/account/code', { countryCode, phone, app: sms !== null });
        setSent(c.needed ? c : null);
        if (!c.needed) stopListening();
        return c.needed;
      } catch (e) { stopListening(); throw e; }
    },
    reset() { stopListening(); setSent(null); setCode(''); },
  };
}
