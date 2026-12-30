import jsQR from 'jsqr';
import { useEffect, useRef, useState } from 'react';
import { Dialog, useWords } from './ui';

/** Reads the square code on a ticket with the device's camera. Pictures never leave the device. */
export function Camera({ onCode, onClose }: { onCode: (code: string) => void; onClose: () => void }) {
  const w = useWords();
  const video = useRef<HTMLVideoElement>(null);
  const [failed, setFailed] = useState(false);
  const found = useRef(onCode);
  useEffect(() => { found.current = onCode; });
  useEffect(() => {
    let over = false;
    let stream: MediaStream | undefined;
    let timer: ReturnType<typeof setTimeout>;
    const canvas = document.createElement('canvas');
    const look = () => {
      const v = video.current;
      if (over || !v) return;
      if (v.videoWidth > 0) {
        const scale = Math.min(1, 640 / v.videoWidth);
        canvas.width = v.videoWidth * scale; canvas.height = v.videoHeight * scale;
        const pen = canvas.getContext('2d', { willReadFrequently: true })!;
        pen.drawImage(v, 0, 0, canvas.width, canvas.height);
        const code = jsQR(pen.getImageData(0, 0, canvas.width, canvas.height).data, canvas.width, canvas.height)?.data.trim();
        if (code) { found.current(code); return; }
      }
      timer = setTimeout(look, 150);
    };
    navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' } }).then(async (s) => {
      stream = s;
      if (over || !video.current) { s.getTracks().forEach((t) => t.stop()); return; }
      video.current.srcObject = s;
      await video.current.play();
      look();
    }).catch(() => { if (!over) setFailed(true); });
    return () => { over = true; clearTimeout(timer); stream?.getTracks().forEach((t) => t.stop()); };
  }, []);
  return <Dialog title={w.t('scan.camera')} onClose={onClose}>{failed ? <p className="note bad">{w.t('scan.cameraFailed')}</p> : <><p className="soft">{w.t('scan.cameraHint')}</p><video ref={video} muted playsInline className="camera" /></>}<button className="btn" onClick={onClose}>{w.t('scan.cameraClose')}</button></Dialog>;
}
