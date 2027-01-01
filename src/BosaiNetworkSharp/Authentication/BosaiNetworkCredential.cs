using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace BosaiNetworkSharp.Authentication;

/// <summary>
/// BosaiNetwork API への認証資格情報の基底クラス
/// </summary>
public abstract class BosaiNetworkCredential : IDisposable
{
	/// <summary>
	/// 有効なアクセストークンを取得する
	/// </summary>
	/// <param name="failedAccessToken">直前のリクエストで 401 となったトークン</param>
	public abstract Task<string> GetAccessTokenAsync(string? failedAccessToken = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// HTTP リクエストへ認証ヘッダを適用し、使用したトークンを返す
	/// </summary>
	public virtual async Task<string> ApplyAuthenticationHeaderAsync(
		HttpRequestMessage request,
		string? failedAccessToken = null,
		CancellationToken cancellationToken = default)
	{
		var token = await GetAccessTokenAsync(failedAccessToken, cancellationToken).ConfigureAwait(false);
		request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
		return token;
	}

	/// <summary>
	/// 資格情報を失効させ、保持しているトークンを破棄する
	/// </summary>
	public virtual Task RevokeAsync(CancellationToken cancellationToken = default)
		=> Task.CompletedTask;

	public virtual void Dispose()
	{
		GC.SuppressFinalize(this);
	}
}
