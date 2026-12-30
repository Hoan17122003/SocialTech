'use client';

import type { ReactNode } from 'react';
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react';
import type { LocalTrack, Room } from 'livekit-client';
import { startRingtone } from '@/features/call/ringtone';
import { chatApi, getChatError } from '@/features/chat/chat-api';
import type { CallIncoming, CallJoin, CallUpdated } from '@/features/chat/contracts';
import { useChat } from '@/providers/chat-provider';

const NOTICE_MS = 5000;

export type ActiveCall = CallJoin & {
    title: string;
    room: Room;
    status: 'connecting' | 'ringing' | 'active';
    // Set when the first other person joins; drives the on-screen timer.
    answeredAt: number | null;
};

type CallContextType = {
    active: ActiveCall | null;
    incoming: CallIncoming | null;
    notice: string | null;
    startCall: (conversationKey: string, title: string, isVideo: boolean) => Promise<void>;
    acceptCall: () => Promise<void>;
    declineCall: () => void;
    hangUp: () => void;
    showNotice: (text: string) => void;
};

const CallContext = createContext<CallContextType | null>(null);

function getMediaError(error: unknown) {
    const name = error instanceof Error ? error.name : '';
    if (name === 'NotAllowedError') return 'Trình duyệt chưa được cấp quyền dùng micro hoặc camera.';
    if (name === 'NotFoundError') return 'Không tìm thấy micro hoặc camera trên thiết bị này.';
    if (name === 'NotReadableError') return 'Micro hoặc camera đang được ứng dụng khác sử dụng.';
    return 'Không mở được micro hoặc camera.';
}

/** Rings and joins calls. The hub carries signaling; audio and video go directly to LiveKit. */
export function CallProvider({ children }: { children: ReactNode }) {
    const { connection, currentUserId, inbox, invoke } = useChat();
    const [active, setActive] = useState<ActiveCall | null>(null);
    const [incoming, setIncoming] = useState<CallIncoming | null>(null);
    const [notice, setNotice] = useState<string | null>(null);
    // The room this tab currently owns. Async steps compare against it to notice a hang-up in between.
    const roomRef = useRef<{ callId: string; room: Room } | null>(null);
    const isJoiningRef = useRef(false);

    const showNotice = useCallback((text: string) => {
        setNotice(text);
        setTimeout(() => setNotice((current) => (current === text ? null : current)), NOTICE_MS);
    }, []);

    /** Releases the microphone, camera and connection of this tab. */
    const leaveRoom = useCallback(() => {
        const current = roomRef.current;
        roomRef.current = null;
        setActive(null);
        void current?.room.disconnect();
    }, []);

    const exitOnServer = useCallback(
        // If this fails the server drops the user itself once the connection has been gone for 30 seconds.
        (callId: string) => void chatApi.exitCall(callId).catch(() => undefined),
        [],
    );

    /** Asks the server to start or accept, then connects to the media room. */
    const join = useCallback(
        async (title: string, request: () => Promise<CallJoin>) => {
            if (roomRef.current || isJoiningRef.current) {
                showNotice('Bạn đang trong một cuộc gọi khác.');
                return;
            }
            if (!navigator.mediaDevices) {
                showNotice('Gọi điện cần trang HTTPS (hoặc localhost) để dùng micro và camera.');
                return;
            }

            isJoiningRef.current = true;
            let callId: string | null = null;
            try {
                // Loaded on demand so pages without a call do not download the media library.
                const { createLocalTracks, DisconnectReason, Room, RoomEvent } = await import('livekit-client');
                const call = await request();
                callId = call.callId;
                const room = new Room({
                    adaptiveStream: true,
                    dynacast: true,
                    // The library would disconnect first and hide from the pagehide handler below which call to exit.
                    disconnectOnPageLeave: false,
                });
                const isCurrent = () => roomRef.current?.room === room;
                roomRef.current = { callId: call.callId, room };

                const markAnswered = () =>
                    setActive((current) =>
                        current?.room === room
                            ? { ...current, status: 'active', answeredAt: current.answeredAt ?? Date.now() }
                            : current,
                    );
                room.on(RoomEvent.ParticipantConnected, markAnswered);
                room.on(RoomEvent.Disconnected, (reason) => {
                    // Not our own hang-up: the network failed or the call was opened in another tab.
                    if (!isCurrent()) return;
                    leaveRoom();
                    // Joining in another tab closes this room, but the user is still in the call.
                    if (reason !== DisconnectReason.DUPLICATE_IDENTITY) exitOnServer(call.callId);
                    showNotice('Cuộc gọi đã bị ngắt kết nối.');
                });
                setActive({ ...call, title, room, status: 'connecting', answeredAt: null });

                // Asked for before connecting: until the user allows a device, browsers hide local network
                // addresses from WebRTC, and a media server on the same machine cannot be reached.
                const tracks: LocalTrack[] = [];
                for (const options of call.isVideo ? [{ audio: true }, { video: true }] : [{ audio: true }]) {
                    try {
                        tracks.push(...(await createLocalTracks(options)));
                    } catch (error) {
                        // Without a device the user can still listen, so the call goes on.
                        showNotice(getMediaError(error));
                    }
                }
                try {
                    if (!isCurrent()) return;
                    await room.connect(call.serverUrl, call.token);
                    if (!isCurrent()) return void room.disconnect();
                    if (room.remoteParticipants.size > 0) markAnswered();
                    else setActive((current) => (current?.room === room ? { ...current, status: 'ringing' } : current));
                    await Promise.all(tracks.map((track) => room.localParticipant.publishTrack(track)));
                } finally {
                    // After a hang-up in between, nothing else would turn the microphone and camera off.
                    if (!isCurrent()) tracks.forEach((track) => track.stop());
                }
                if (!isCurrent()) void room.disconnect();
            } catch (error) {
                console.warn('The call could not be joined.', error);
                if (callId && roomRef.current?.callId === callId) {
                    leaveRoom();
                    exitOnServer(callId);
                    showNotice('Không kết nối được máy chủ cuộc gọi.');
                } else if (!callId) {
                    showNotice(getChatError(error));
                }
            } finally {
                isJoiningRef.current = false;
            }
        },
        [exitOnServer, leaveRoom, showNotice],
    );

    const startCall = useCallback(
        (conversationKey: string, title: string, isVideo: boolean) =>
            join(title, () => invoke<CallJoin>('StartCall', conversationKey, isVideo)),
        [invoke, join],
    );

    const incomingTitle = incoming
        ? (inbox.find((x) => x.conversationKey === incoming.conversationKey)?.title ??
          incoming.conversationTitle ??
          incoming.callerName)
        : '';

    const acceptCall = useCallback(async () => {
        if (!incoming) return;
        setIncoming(null);
        await join(incomingTitle, () => invoke<CallJoin>('AcceptCall', incoming.callId));
    }, [incoming, incomingTitle, invoke, join]);

    const declineCall = useCallback(() => {
        if (!incoming) return;
        setIncoming(null);
        exitOnServer(incoming.callId);
    }, [exitOnServer, incoming]);

    const hangUp = useCallback(() => {
        const callId = roomRef.current?.callId;
        leaveRoom();
        if (callId) exitOnServer(callId);
    }, [exitOnServer, leaveRoom]);

    // A reloaded page is online again at once, so the server would keep its user in the call forever.
    useEffect(() => {
        window.addEventListener('pagehide', hangUp);
        return () => window.removeEventListener('pagehide', hangUp);
    }, [hangUp]);

    useEffect(() => {
        if (!connection) return;

        const onIncoming = (call: CallIncoming) => setIncoming((current) => current ?? call);
        const onUpdated = (update: CallUpdated) => {
            const isMe = String(update.userId) === currentUserId;
            // Answered or declined in another tab, given up by the caller, or timed out.
            if (update.isEnded || isMe) {
                setIncoming((current) => (current?.callId === update.callId ? null : current));
            }
            if (roomRef.current?.callId !== update.callId) return;
            if (update.isEnded || (isMe && update.state !== 'joined')) {
                leaveRoom();
                if (!isMe && update.state === 'declined') showNotice('Người nhận đã từ chối cuộc gọi.');
                else if (!isMe && update.state === 'missed') showNotice('Không có ai trả lời.');
                else if (!isMe) showNotice('Cuộc gọi đã kết thúc.');
            }
        };
        connection.on('call.incoming', onIncoming);
        connection.on('call.updated', onUpdated);
        return () => {
            connection.off('call.incoming', onIncoming);
            connection.off('call.updated', onUpdated);
            // The connection object is only replaced on logout, which must not leave a microphone open.
            setIncoming(null);
            leaveRoom();
        };
    }, [connection, currentUserId, leaveRoom, showNotice]);

    const isRinging = incoming !== null || active?.status === 'ringing';
    useEffect(() => (isRinging ? startRingtone() : undefined), [isRinging]);

    const value = useMemo(
        () => ({ active, incoming, notice, startCall, acceptCall, declineCall, hangUp, showNotice }),
        [active, incoming, notice, startCall, acceptCall, declineCall, hangUp, showNotice],
    );
    return <CallContext.Provider value={value}>{children}</CallContext.Provider>;
}

export function useCall() {
    const context = useContext(CallContext);
    if (!context) throw new Error('useCall must be used inside CallProvider');
    return context;
}
