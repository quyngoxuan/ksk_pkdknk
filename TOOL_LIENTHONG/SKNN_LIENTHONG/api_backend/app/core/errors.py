"""Consistent failures without returning SQL, credentials or submitted payloads."""
import logging
import time
import uuid
import sqlite3

from fastapi import Request
from fastapi.exceptions import RequestValidationError, ResponseValidationError
from fastapi.responses import JSONResponse
from sqlalchemy.exc import SQLAlchemyError
from starlette.exceptions import HTTPException

logger = logging.getLogger('sknn.api')


def error_response(request, status, code, detail, headers=None):
    response_headers = dict(headers or {})
    response_headers['X-Request-ID'] = getattr(request.state,'request_id','')
    return JSONResponse(status_code=status, headers=response_headers,
        content={'detail':detail,'error':{'code':code,'request_id':getattr(request.state,'request_id','')}})


def install_error_handlers(app):
    @app.middleware('http')
    async def request_context(request: Request, call_next):
        request.state.request_id = uuid.uuid4().hex
        started = time.perf_counter()
        response = await call_next(request)
        response.headers['X-Request-ID'] = request.state.request_id
        route = request.scope.get('route')
        logger.info('%s %s status=%s duration_ms=%s request_id=%s', request.method,
            getattr(route,'path','unmatched'), response.status_code,
            round((time.perf_counter()-started)*1000), request.state.request_id)
        return response

    @app.exception_handler(HTTPException)
    async def http_error(request, exc):
        codes = {401:'UNAUTHORIZED',403:'FORBIDDEN',404:'NOT_FOUND',409:'CONFLICT',422:'INVALID_REQUEST',503:'SERVICE_UNAVAILABLE',504:'GATEWAY_TIMEOUT'}
        return error_response(request,exc.status_code,codes.get(exc.status_code,'HTTP_ERROR'),exc.detail,exc.headers)

    @app.exception_handler(RequestValidationError)
    async def validation_error(request, exc):
        details = [{'loc':list(e['loc']),'msg':e['msg'],'type':e['type']} for e in exc.errors()]
        return error_response(request,422,'VALIDATION_ERROR',details)

    @app.exception_handler(SQLAlchemyError)
    async def database_error(request, exc):
        logger.error('database_unavailable type=%s request_id=%s',type(exc).__name__,request.state.request_id)
        return error_response(request,503,'DATABASE_UNAVAILABLE','Không thể truy vấn dữ liệu. Kiểm tra kết nối cơ sở dữ liệu.')

    @app.exception_handler(ResponseValidationError)
    async def response_error(request, exc):
        logger.error('source_contract_mismatch request_id=%s',request.state.request_id)
        return error_response(request,500,'SOURCE_DATA_INVALID','Dữ liệu nguồn không khớp cấu trúc API. Tra cứu nhật ký bằng request_id.')

    @app.exception_handler(sqlite3.Error)
    async def audit_error(request, exc):
        logger.error('audit_unavailable type=%s request_id=%s',type(exc).__name__,request.state.request_id)
        return error_response(request,503,'AUDIT_UNAVAILABLE','Kho nhật ký tạm thời không truy cập được.')

    @app.exception_handler(Exception)
    async def unexpected_error(request, exc):
        logger.error('unexpected_error type=%s request_id=%s',type(exc).__name__,request.state.request_id)
        return error_response(request,500,'INTERNAL_ERROR','Lỗi xử lý. Tra cứu nhật ký bằng request_id.')
