'use client';

import { useEffect, useReducer, useRef, useState } from 'react';
import type { Participant, Track, TrackPublication } from 'livekit-client';
import { cn } from '@/common/utils/cn';
import { ChatAvatar } from '@/features/chat/components/chat-avatar';
import type { ChatIconName } from '@/features/chat/components/chat-icon';
import { ChatIcon, IconButton } from '@/features/chat/components/chat-icon';
import type { ActiveCall } from '@/providers/call-provider';
import { useCall } from '@/providers/call-provider';

// String values of RoomEvent; importing the enum would load the media library on every page.
const ROOM_EVENTS = [
    'participantConnected',
    'participantDisconnected',
    'trackSubscribed',
    'trackUnsubscribed',
    'trackMuted',
    'trackUnmuted',
    'localTrackPublished',
    'localTrackUnpublished',
    'activeSpeakersChanged',
    'connectionStateChanged',
    'audioPlaybackChanged',
] as const;

export function CallOverlay() {
    const { active, incoming, notice, acceptCall, declineCall } = useCall();
    return (
        <>
            {notice && (
                <p
                    role="status"
                    className="fixed left-1/2 top-20 z-[70] -translate-x-1/2 rounded-full bg-black/85 px-5 py-2.5 text-sm text-white shadow-xl"
                >
                    {notice}
                </p>
            )}
            {incoming && (
                <div
                    role="alertdialog"
                    aria-label={`Cuộc gọi đến từ ${incoming.callerName}`}
                    className="fixed right-4 top-20 z-[65] flex w-[min(21rem,calc(100vw-2rem))] items-center gap-3 rounded-3xl border border-[var(--line)] bg-[var(--background-soft)] p-4 shadow-2xl"
                >
                    <ChatAvatar name={incoming.callerName} />
                    <div className="min-w-0 flex-1">
                        <p className="truncate font-bold">{incoming.callerName}</p>
                        <p className="truncate text-xs text-[var(--muted)]">
                            {incoming.isVideo ? 'Gọi video' : 'Gọi thoại'}
                            {!incoming.isDirect && ` · ${incoming.conversationTitle ?? 'Nhóm'}`}
                        </p>
                    </div>
                    <IconButton
                        icon="close"
                        label="Từ chối"
                        onClick={declineCall}
                        className="bg-red-600 text-white hover:bg-red-700"
                    />
                    <IconButton
                        icon={incoming.isVideo ? 'video' : 'phone'}
                        label="Trả lời"
                        onClick={() => void acceptCall()}
                        disabled={active !== null}
                        className="bg-emerald-600 text-white hover:bg-emerald-700"
                    />
                </div>
            )}
            {active && <ActiveCallView key={active.callId} call={active} />}
        </>
    );
}

function ActiveCallView({ call }: { call: ActiveCall }) {
    const { hangUp, showNotice } = useCall();
    const [isMinimized, setIsMinimized] = useState(false);
    // LiveKit mutates the room in place, so its events are what tells React to read it again.
    const [, rerender] = useReducer((count: number) => count + 1, 0);
    const { room } = call;

    useEffect(() => {
        ROOM_EVENTS.forEach((event) => room.on(event, rerender));
        return () => ROOM_EVENTS.forEach((event) => void room.off(event, rerender));
    }, [room]);

    const local = room.localParticipant;
    const remotes = [...room.remoteParticipants.values()];
    const count = remotes.length + 1;

    async function toggle(device: 'micro' | 'camera') {
        try {
            if (device === 'micro') await local.setMicrophoneEnabled(!local.isMicrophoneEnabled);
            else await local.setCameraEnabled(!local.isCameraEnabled);
        } catch {
            showNotice(`Không mở được ${device}. Hãy kiểm tra quyền của trình duyệt.`);
        }
    }

    const status =
        call.status === 'connecting' ? (
            'Đang kết nối...'
        ) : room.state === 'reconnecting' || room.state === 'signalReconnecting' ? (
            'Mạng yếu, đang kết nối lại...'
        ) : call.answeredAt === null ? (
            'Đang đổ chuông...'
        ) : (
            <CallTimer since={call.answeredAt} />
        );

    return (
        <section
            aria-label={`Cuộc gọi: ${call.title}`}
            className={cn(
                'fixed z-[60] flex flex-col bg-slate-950 text-white',
                isMinimized
                    ? 'bottom-4 left-4 h-60 w-72 overflow-hidden rounded-3xl border border-white/20 shadow-2xl'
                    : 'inset-0',
            )}
        >
            <header className="flex items-center gap-2 px-4 py-3">
                <div className="min-w-0 flex-1">
                    <h2 className="truncate font-bold">{call.title}</h2>
                    <p role="status" className="text-xs text-white/70">
                        {status}
                    </p>
                </div>
                <IconButton
                    icon={isMinimized ? 'expand' : 'minus'}
                    label={isMinimized ? 'Phóng to' : 'Thu nhỏ để nhắn tin'}
                    onClick={() => setIsMinimized(!isMinimized)}
                    className="hover:bg-white/15"
                />
            </header>

            {!room.canPlaybackAudio && (
                <button
                    type="button"
                    onClick={() => void room.startAudio()}
                    className="mx-auto cursor-pointer rounded-full bg-amber-500 px-4 py-1.5 text-sm font-semibold text-black"
                >
                    Bấm để bật âm thanh
                </button>
            )}

            <div
                className={cn(
                    'grid min-h-0 flex-1 auto-rows-fr gap-2 overflow-y-auto p-2',
                    isMinimized || count === 1
                        ? 'grid-cols-1'
                        : count <= 4
                          ? 'grid-cols-1 sm:grid-cols-2'
                          : count <= 9
                            ? 'grid-cols-2 sm:grid-cols-3'
                            : 'grid-cols-3 sm:grid-cols-5',
                )}
            >
                {remotes.map((participant, index) => (
                    // Hidden tiles stay mounted in the small view because they also play that person's audio.
                    <ParticipantTile
                        key={participant.identity}
                        participant={participant}
                        isHidden={isMinimized && index > 0}
                    />
                ))}
                <ParticipantTile participant={local} isLocal isHidden={isMinimized && remotes.length > 0} />
            </div>

            <footer className="flex items-center justify-center gap-4 p-3">
                <CallButton
                    icon={local.isMicrophoneEnabled ? 'mic' : 'micOff'}
                    label={local.isMicrophoneEnabled ? 'Tắt micro' : 'Bật micro'}
                    isOff={!local.isMicrophoneEnabled}
                    onClick={() => void toggle('micro')}
                />
                <CallButton
                    icon={local.isCameraEnabled ? 'video' : 'videoOff'}
                    label={local.isCameraEnabled ? 'Tắt camera' : 'Bật camera'}
                    isOff={!local.isCameraEnabled}
                    onClick={() => void toggle('camera')}
                />
                <button
                    type="button"
                    aria-label="Kết thúc cuộc gọi"
                    title="Kết thúc cuộc gọi"
                    onClick={hangUp}
                    className="flex h-12 w-16 cursor-pointer items-center justify-center rounded-full bg-red-600 transition hover:bg-red-700"
                >
                    <ChatIcon name="phone" className="h-5 w-5 rotate-[135deg]" />
                </button>
            </footer>
        </section>
    );
}

type CallButtonProps = { icon: ChatIconName; label: string; isOff: boolean; onClick: () => void };

function CallButton({ icon, label, isOff, onClick }: CallButtonProps) {
    return (
        <IconButton
            icon={icon}
            label={label}
            onClick={onClick}
            className={cn(
                'h-12 w-12',
                isOff ? 'bg-white text-slate-900 hover:bg-white/80' : 'bg-white/15 hover:bg-white/25',
            )}
        />
    );
}

function CallTimer({ since }: { since: number }) {
    const [seconds, setSeconds] = useState(0);
    useEffect(() => {
        const timer = setInterval(() => setSeconds(Math.floor((Date.now() - since) / 1000)), 1000);
        return () => clearInterval(timer);
    }, [since]);
    const pad = (value: number) => String(value).padStart(2, '0');
    return `${pad(Math.floor(seconds / 60))}:${pad(seconds % 60)}`;
}

type ParticipantTileProps = { participant: Participant; isLocal?: boolean; isHidden?: boolean };

function ParticipantTile({ participant, isLocal, isHidden }: ParticipantTileProps) {
    const publications = [...participant.trackPublications.values()] as TrackPublication[];
    const video = publications.find((x) => x.kind === 'video' && x.track && !x.isMuted)?.track;
    const audio = publications.find((x) => x.kind === 'audio' && x.track)?.track;
    const name = isLocal ? 'Bạn' : participant.name || 'Người tham gia';

    return (
        <div
            className={cn(
                'relative flex min-h-24 items-center justify-center overflow-hidden rounded-2xl bg-slate-800 ring-2 transition',
                participant.isSpeaking ? 'ring-emerald-400' : 'ring-transparent',
                isHidden && 'hidden',
            )}
        >
            {video ? (
                <MediaElement track={video} isMirrored={isLocal} />
            ) : (
                <ChatAvatar name={name} className="h-20 w-20 text-2xl" />
            )}
            {/* Playing one's own microphone back would cause an echo. */}
            {audio && !isLocal && <MediaElement track={audio} />}
            <span className="absolute bottom-2 left-2 flex items-center gap-1.5 rounded-full bg-black/60 px-2.5 py-1 text-xs">
                {!participant.isMicrophoneEnabled && <ChatIcon name="micOff" className="h-3.5 w-3.5 text-red-400" />}
                {name}
            </span>
        </div>
    );
}

/** Connects a LiveKit track to a media element for as long as it is on screen. */
function MediaElement({ track, isMirrored }: { track: Track; isMirrored?: boolean }) {
    const ref = useRef<HTMLVideoElement & HTMLAudioElement>(null);
    useEffect(() => {
        const element = ref.current;
        if (!element) return;
        track.attach(element);
        return () => {
            track.detach(element);
        };
    }, [track]);

    return track.kind === 'audio' ? (
        <audio ref={ref} autoPlay />
    ) : (
        <video
            ref={ref}
            autoPlay
            playsInline
            muted
            className={cn('h-full w-full object-cover', isMirrored && '-scale-x-100')}
        />
    );
}
