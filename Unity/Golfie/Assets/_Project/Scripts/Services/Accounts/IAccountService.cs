using System;
using System.Threading.Tasks;

namespace Golfie.Services
{
	/// <summary>
	///     The player's game identity. Login-provider identifiers and credentials stay inside authentication.
	/// </summary>
	public interface IAccountService
	{
		string PlayerId { get; }
		string Username { get; }
		bool IsLinked { get; }
		bool CanSwitchAccount { get; }
		event Action IdentityChanged;

		Task<bool> ConnectAsync();
		Task LinkAsync();
		Task RestoreAsync();
		Task RenameAsync(string username);
		void CancelBrowser();
	}

	/// <summary>
	///     The selected sign-in already belongs to a different player; switching requires an explicit choice.
	/// </summary>
	public sealed class AccountLinkConflictException : InvalidOperationException
	{
		internal AccountLinkConflictException(Exception innerException)
			: base("This sign-in belongs to another player.", innerException) { }
	}
}
