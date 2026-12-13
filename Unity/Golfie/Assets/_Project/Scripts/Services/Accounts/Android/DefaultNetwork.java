package com.golfie.connectivity;

import android.content.Context;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkCapabilities;

/** Reports a usable default route, including transitions into and out of captive portals. */
public final class DefaultNetwork extends ConnectivityManager.NetworkCallback {
    public interface Listener {
        void changed(boolean online);
    }

    private final ConnectivityManager connectivity;
    private final Listener listener;
    private boolean online;

    public DefaultNetwork(Context context, Listener listener, boolean initial) {
        this.listener = listener;
        online = initial;
        connectivity = context.getSystemService(ConnectivityManager.class);
        connectivity.registerDefaultNetworkCallback(this);
    }

    @Override public void onCapabilitiesChanged(Network network, NetworkCapabilities capabilities) {
        setOnline(capabilities.hasCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET)
            && capabilities.hasCapability(NetworkCapabilities.NET_CAPABILITY_VALIDATED));
    }

    @Override public void onLost(Network network) {
        setOnline(false);
    }

    private void setOnline(boolean value) {
        if (online == value) return;
        online = value;
        listener.changed(value);
    }

    public void close() {
        connectivity.unregisterNetworkCallback(this);
    }
}
