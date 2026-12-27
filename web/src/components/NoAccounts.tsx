import { Link } from "react-router";
import { Empty } from "./Messages";

export const NoAccounts = () => (
  <Empty>
    <p>
      <Link to="/accounts">Create an account first</Link>, to have somewhere to keep your transactions.
    </p>
  </Empty>
);
