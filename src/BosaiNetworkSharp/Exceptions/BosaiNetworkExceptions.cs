using BosaiNetworkSharp.ApiResponses.V1;
using System;
using System.Net;

namespace BosaiNetworkSharp.Exceptions;

/// <summary>
/// BosaiNetworkSharp の基底例外
/// </summary>
public class BosaiNetworkException : Exception
{
	public BosaiNetworkException(string message, Exception? innerException = null)
		: base(message, innerException)
	{
	}
}

/// <summary>
/// BosaiNetwork の OAuth 認証・認可に失敗した、またはトークンが失効した場合の例外
/// </summary>
public class BosaiNetworkAuthenticationException : BosaiNetworkException
{
	public string? ErrorCode { get; }

	public BosaiNetworkAuthenticationException(string message, string? errorCode = null, Exception? innerException = null)
		: base(message, innerException)
	{
		ErrorCode = errorCode;
	}
}

/// <summary>
/// BosaiNetwork REST API がエラーレスポンスを返した場合の例外
/// </summary>
public class BosaiNetworkApiException : BosaiNetworkException
{
	public HttpStatusCode StatusCode { get; }
	public string? ErrorCode { get; }
	public BosaiNetworkErrorResponse? ErrorResponse { get; }

	public BosaiNetworkApiException(
		HttpStatusCode statusCode,
		string message,
		string? errorCode = null,
		BosaiNetworkErrorResponse? errorResponse = null,
		Exception? innerException = null)
		: base(message, innerException)
	{
		StatusCode = statusCode;
		ErrorCode = errorCode;
		ErrorResponse = errorResponse;
	}
}
