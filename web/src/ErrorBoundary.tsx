import { Component, type ReactNode } from "react";

/** An error of the page itself: without this, it would be left blank. */
export class ErrorBoundary extends Component<{ children: ReactNode }, { failed: boolean }> {
  state = { failed: false };

  static getDerivedStateFromError() {
    return { failed: true };
  }

  render() {
    if (!this.state.failed) {
      return this.props.children;
    }

    return (
      <main role="alert">
        <h1>Something went wrong</h1>
        <p>Your data is safe. Reload the page to continue.</p>
        <button onClick={() => location.reload()}>Reload</button>
      </main>
    );
  }
}
